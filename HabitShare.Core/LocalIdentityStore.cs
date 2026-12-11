using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NBitcoin;
using NBitcoin.Secp256k1;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using SHA256 = System.Security.Cryptography.SHA256;

using HabitShare.Core.Localization;

namespace HabitShare.Core;

/// <summary>
/// The user's local identity. <see cref="PublicKey"/> is the Ed25519 key that
/// identifies the user and signs invitations/check-in snapshots.
/// <see cref="NostrPublicKey"/> is a secp256k1 key deterministically derived from
/// the same seed so standard Nostr relays can carry encrypted sync events.
/// </summary>
public sealed record LocalIdentity(
    string DisplayName,
    string PublicKey,
    string UserId,
    string NostrPublicKey,
    string? RecoveryPhrase = null);

/// <summary>
/// Creates and stores the local Ed25519 identity, its derived Nostr transport
/// key, and the encrypted password-protected backup format.
/// </summary>
public sealed class LocalIdentityStore
{
    private const int IdentityVersion = 3;
    private const int BackupVersion = 3;
    private const int MinimumIterations = 600_000;
    private const int MaximumIterations = 1_000_000;
    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int KeySize = 32;
    private const string KeyDerivationSalt = "HabitShare identity v3";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string _filePath;

    public LocalIdentityStore(string? filePath = null)
    {
        _filePath = Path.GetFullPath(filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HabitShare",
            "identity-ed25519.json"));
    }

    public string DataDirectory => Path.GetDirectoryName(_filePath)
        ?? throw new InvalidOperationException("Could not determine the identity data directory.");

    public bool HasIdentity => File.Exists(_filePath);

    /// <summary>Creates the first local identity and returns its one-time recovery phrase.</summary>
    public LocalIdentity CreateNew(string displayName)
    {
        if (HasIdentity)
        {
            throw new InvalidOperationException(Localizer.Instance.T("IdentityExists"));
        }

        var mnemonic = new Mnemonic(Wordlist.English, WordCount.Twelve);
        var phrase = mnemonic.ToString();
        var identity = CreateIdentity(phrase, displayName);
        SaveIdentity(identity);
        return ToPublicIdentity(identity, phrase);
    }

    public LocalIdentity GetOrCreate(string displayName = "HabitShare user")
    {
        if (HasIdentity)
        {
            return ToPublicIdentity(ReadIdentity());
        }

        return CreateNew(displayName);
    }

    public LocalIdentity UpdateDisplayName(string displayName)
    {
        var document = ReadIdentity();
        document.DisplayName = ValidateDisplayName(displayName);
        SaveIdentity(document);
        return ToPublicIdentity(document);
    }

    public LocalIdentity RestoreFromRecoveryPhrase(string recoveryPhrase, string displayName)
    {
        var document = CreateIdentity(recoveryPhrase, displayName);
        SaveIdentity(document);
        return ToPublicIdentity(document);
    }

    public string CreateEncryptedBackup(string password)
    {
        ValidatePassword(password);
        var document = ReadIdentity();
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(document, JsonOptions);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];
        var key = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            MinimumIterations,
            HashAlgorithmName.SHA256,
            KeySize);

        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, plaintext, ciphertext, tag);
            var backup = new EncryptedBackup
            {
                Version = BackupVersion,
                Iterations = MinimumIterations,
                Salt = Convert.ToBase64String(salt),
                Nonce = Convert.ToBase64String(nonce),
                Ciphertext = Convert.ToBase64String(ciphertext),
                Tag = Convert.ToBase64String(tag)
            };
            return Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(backup, JsonOptions));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public LocalIdentity RestoreEncryptedBackup(string backupText, string password)
    {
        ValidatePassword(password);
        if (string.IsNullOrWhiteSpace(backupText) || backupText.Length > 16_384)
        {
            throw new InvalidDataException(Localizer.Instance.T("BackupEmptyOrLarge"));
        }

        byte[] backupBytes;
        try
        {
            backupBytes = Convert.FromBase64String(backupText.Trim());
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException(Localizer.Instance.T("BackupNotBase64"), exception);
        }

        var backup = JsonSerializer.Deserialize<EncryptedBackup>(backupBytes, JsonOptions)
            ?? throw new InvalidDataException(Localizer.Instance.T("BackupDataEmpty"));
        if (backup.Version != BackupVersion
            || backup.Iterations is < MinimumIterations or > MaximumIterations)
        {
            throw new InvalidDataException(Localizer.Instance.T("BackupUnsupported"));
        }

        var salt = DecodeBase64(backup.Salt, SaltSize, "salt");
        var nonce = DecodeBase64(backup.Nonce, NonceSize, "nonce");
        var ciphertext = DecodeBase64(backup.Ciphertext, minimumLength: 1, "encrypted data");
        var tag = DecodeBase64(backup.Tag, TagSize, "authentication tag");
        var key = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            backup.Iterations,
            HashAlgorithmName.SHA256,
            KeySize);
        var plaintext = new byte[ciphertext.Length];

        try
        {
            try
            {
                using var aes = new AesGcm(key, TagSize);
                aes.Decrypt(nonce, ciphertext, tag, plaintext);
            }
            catch (CryptographicException exception)
            {
                throw new CryptographicException("The backup could not be decrypted. Check the password and backup data.", exception);
            }

            var identity = JsonSerializer.Deserialize<IdentityDocument>(plaintext, JsonOptions)
                ?? throw new InvalidDataException("The decrypted identity data is empty.");
            ValidateIdentity(identity);
            SaveIdentity(identity);
            return ToPublicIdentity(identity);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <summary>Signs identity data (invitations, acceptances, check-in snapshots) with Ed25519.</summary>
    internal byte[] SignIdentityData(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var identity = ReadIdentity();
        var privateKey = Convert.FromBase64String(identity.IdentityPrivateKey);
        try
        {
            var signer = new Ed25519Signer();
            signer.Init(true, new Ed25519PrivateKeyParameters(privateKey, 0));
            signer.BlockUpdate(data, 0, data.Length);
            return signer.GenerateSignature();
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("The local Ed25519 private key is invalid.", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(privateKey);
        }
    }

    /// <summary>Signs a Nostr event body with the derived secp256k1/BIP-340 key.</summary>
    internal byte[] SignNostrData(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var identity = ReadIdentity();
        var privateKey = Convert.FromBase64String(identity.NostrPrivateKey);
        var messageHash = SHA256.HashData(data);
        try
        {
            using var key = Context.Instance.CreateECPrivKey(privateKey);
            return key.SignBIP340(messageHash).ToBytes();
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("The local Nostr private key is invalid.", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(privateKey);
        }
    }

    internal byte[] DeriveNip44ConversationKey(string peerNostrPublicKey)
    {
        var identity = ReadIdentity();
        var privateKeyBytes = Convert.FromBase64String(identity.NostrPrivateKey);
        byte[] peerPublicKeyBytes;
        try
        {
            peerPublicKeyBytes = Convert.FromHexString(peerNostrPublicKey);
        }
        catch (FormatException exception)
        {
            CryptographicOperations.ZeroMemory(privateKeyBytes);
            throw new InvalidDataException("The peer Nostr public key is malformed.", exception);
        }

        try
        {
            if (peerPublicKeyBytes.Length != 32
                || !Context.Instance.TryCreateXOnlyPubKey(peerPublicKeyBytes, out var peerXOnlyKey)
                || peerXOnlyKey is null)
            {
                throw new InvalidDataException("The peer Nostr public key is invalid.");
            }

            var compressedPeerKey = new byte[33];
            compressedPeerKey[0] = 0x02;
            peerPublicKeyBytes.CopyTo(compressedPeerKey, 1);
            var peerPoint = Context.Instance.CreatePubKey(compressedPeerKey);
            var sharedPoint = peerPoint.TweakMul(privateKeyBytes);
            var sharedX = sharedPoint.ToXOnlyPubKey().ToBytes();
            try
            {
                return Nip44V2.HkdfExtract(sharedX, "nip44-v2"u8);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(sharedX);
                CryptographicOperations.ZeroMemory(compressedPeerKey);
            }
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("The NIP-44 shared key could not be derived.", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(privateKeyBytes);
            CryptographicOperations.ZeroMemory(peerPublicKeyBytes);
        }
    }

    internal static bool VerifyIdentitySignature(string publicKey, byte[] data, byte[] signature)
    {
        if (data is null || signature is null || signature.Length != 64)
        {
            return false;
        }

        try
        {
            var publicKeyBytes = Convert.FromHexString(publicKey);
            if (publicKeyBytes.Length != 32)
            {
                return false;
            }

            var verifier = new Ed25519Signer();
            verifier.Init(false, new Ed25519PublicKeyParameters(publicKeyBytes, 0));
            verifier.BlockUpdate(data, 0, data.Length);
            return verifier.VerifySignature(signature);
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            return false;
        }
    }

    internal static bool VerifyNostrSignature(string publicKey, byte[] data, byte[] signature)
    {
        try
        {
            var publicKeyBytes = Convert.FromHexString(publicKey);
            var messageHash = SHA256.HashData(data);
            if (!Context.Instance.TryCreateXOnlyPubKey(publicKeyBytes, out var key)
                || !SecpSchnorrSignature.TryCreate(signature, out var parsedSignature)
                || key is null
                || parsedSignature is null)
            {
                return false;
            }

            return key.SigVerifyBIP340(parsedSignature, messageHash);
        }
        catch (FormatException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    internal static string GetFingerprint(string publicKey)
    {
        byte[] publicKeyBytes;
        try
        {
            publicKeyBytes = Convert.FromHexString(publicKey);
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException("The Ed25519 public key is malformed.", exception);
        }

        if (publicKeyBytes.Length != 32)
        {
            throw new InvalidDataException("The Ed25519 public key is invalid.");
        }

        try
        {
            _ = new Ed25519PublicKeyParameters(publicKeyBytes, 0);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("The Ed25519 public key is invalid.", exception);
        }

        return Convert.ToHexString(SHA256.HashData(publicKeyBytes)).ToLowerInvariant();
    }

    internal static void ValidateNostrPublicKey(string publicKey)
    {
        byte[] bytes;
        try
        {
            bytes = Convert.FromHexString(publicKey);
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException("The Nostr public key is malformed.", exception);
        }

        if (bytes.Length != 32 || !Context.Instance.TryCreateXOnlyPubKey(bytes, out _))
        {
            throw new InvalidDataException("The Nostr public key is invalid.");
        }
    }

    internal static string ValidateDisplayName(string displayName)
    {
        if (displayName is null)
        {
            throw new ArgumentException("A display name is required.", nameof(displayName));
        }

        var normalized = displayName.Trim();
        if (normalized.Length is < 1 or > 48 || normalized.Any(char.IsControl))
        {
            throw new ArgumentException("Display names must contain 1-48 non-control characters.", nameof(displayName));
        }

        return normalized;
    }

    private static IdentityDocument CreateIdentity(string recoveryPhrase, string displayName)
    {
        if (string.IsNullOrWhiteSpace(recoveryPhrase))
        {
            throw new InvalidDataException(Localizer.Instance.T("PhraseRequired"));
        }

        try
        {
            var mnemonic = new Mnemonic(recoveryPhrase.Trim(), Wordlist.English);
            if (mnemonic.Words.Length is not (12 or 24) || !mnemonic.IsValidChecksum)
            {
                throw new InvalidDataException(Localizer.Instance.T("PhraseWordCount"));
            }

            var seed = mnemonic.DeriveSeed();
            try
            {
                var identityPrivateKey = DeriveSeedKey(seed, "identity-ed25519");
                var identityPublicKey = CreateEd25519PublicKey(identityPrivateKey);
                var nostrPrivateKey = DeriveNostrPrivateKey(seed);
                var nostrPublicKey = CreateNostrPublicKey(nostrPrivateKey);
                return new IdentityDocument
                {
                    Version = IdentityVersion,
                    DisplayName = ValidateDisplayName(displayName),
                    IdentityPrivateKey = Convert.ToBase64String(identityPrivateKey),
                    IdentityPublicKey = Convert.ToHexString(identityPublicKey).ToLowerInvariant(),
                    NostrPrivateKey = Convert.ToBase64String(nostrPrivateKey),
                    NostrPublicKey = Convert.ToHexString(nostrPublicKey).ToLowerInvariant()
                };
            }
            finally
            {
                CryptographicOperations.ZeroMemory(seed);
            }
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException(Localizer.Instance.T("PhraseInvalid"), exception);
        }
    }

    private static byte[] DeriveSeedKey(byte[] seed, string label)
        => HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            seed,
            KeySize,
            Encoding.UTF8.GetBytes(KeyDerivationSalt),
            Encoding.UTF8.GetBytes(label));

    private static byte[] CreateEd25519PublicKey(byte[] privateKey)
    {
        try
        {
            return new Ed25519PrivateKeyParameters(privateKey, 0).GeneratePublicKey().GetEncoded();
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("The derived Ed25519 key is invalid.", exception);
        }
    }

    private static byte[] DeriveNostrPrivateKey(byte[] seed)
    {
        for (var counter = 0; counter < 8; counter++)
        {
            var candidate = DeriveSeedKey(seed, $"nostr-secp256k1/{counter}");
            try
            {
                using var key = Context.Instance.CreateECPrivKey(candidate);
                _ = key.CreateXOnlyPubKey();
                return candidate;
            }
            catch (ArgumentException)
            {
                CryptographicOperations.ZeroMemory(candidate);
            }
        }

        throw new InvalidOperationException("Could not derive a valid Nostr key from the recovery phrase.");
    }

    private static byte[] CreateNostrPublicKey(byte[] privateKey)
    {
        try
        {
            using var key = Context.Instance.CreateECPrivKey(privateKey);
            return key.CreateXOnlyPubKey().ToBytes();
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("The derived Nostr key is invalid.", exception);
        }
    }

    private IdentityDocument ReadIdentity()
    {
        if (!File.Exists(_filePath))
        {
            throw new InvalidOperationException(Localizer.Instance.T("IdentityMissing"));
        }

        try
        {
            var identity = JsonSerializer.Deserialize<IdentityDocument>(File.ReadAllText(_filePath), JsonOptions)
                ?? throw new InvalidDataException(Localizer.Instance.T("IdentityFileEmpty"));
            ValidateIdentity(identity);
            return identity;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(Localizer.Instance.T("IdentityFileInvalid"), exception);
        }
    }

    private void SaveIdentity(IdentityDocument identity)
    {
        ValidateIdentity(identity);
        Directory.CreateDirectory(DataDirectory);
        var temporaryPath = _filePath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(identity, JsonOptions));
        File.Move(temporaryPath, _filePath, overwrite: true);
    }

    private static void ValidateIdentity(IdentityDocument identity)
    {
        if (identity.Version != IdentityVersion)
        {
            throw new InvalidDataException(Localizer.Instance.T("IdentityVersionUnsupported"));
        }

        _ = ValidateDisplayName(identity.DisplayName);
        var identityPrivateKey = DecodeKey(identity.IdentityPrivateKey, "Ed25519 private key");
        var identityPublicKey = DecodeHexKey(identity.IdentityPublicKey, "Ed25519 public key");
        var nostrPrivateKey = DecodeKey(identity.NostrPrivateKey, "Nostr private key");
        var nostrPublicKey = DecodeHexKey(identity.NostrPublicKey, "Nostr public key");

        try
        {
            var derivedIdentityPublicKey = CreateEd25519PublicKey(identityPrivateKey);
            if (!CryptographicOperations.FixedTimeEquals(derivedIdentityPublicKey, identityPublicKey))
            {
                throw new InvalidDataException("The local Ed25519 public and private keys do not match.");
            }

            var derivedNostrPublicKey = CreateNostrPublicKey(nostrPrivateKey);
            if (!CryptographicOperations.FixedTimeEquals(derivedNostrPublicKey, nostrPublicKey))
            {
                throw new InvalidDataException("The local Nostr public and private keys do not match.");
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(identityPrivateKey);
            CryptographicOperations.ZeroMemory(nostrPrivateKey);
        }
    }

    private static LocalIdentity ToPublicIdentity(IdentityDocument document, string? recoveryPhrase = null)
    {
        var userId = GetFingerprint(document.IdentityPublicKey);
        return new LocalIdentity(
            document.DisplayName,
            document.IdentityPublicKey,
            userId,
            document.NostrPublicKey,
            recoveryPhrase);
    }

    private static byte[] DecodeKey(string value, string label)
    {
        try
        {
            var bytes = Convert.FromBase64String(value);
            if (bytes.Length != KeySize)
            {
                throw new InvalidDataException(Localizer.Instance.T("IdentityFieldInvalidLength", label));
            }

            return bytes;
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException(Localizer.Instance.T("IdentityFieldMalformed", label), exception);
        }
    }

    private static byte[] DecodeHexKey(string value, string label)
    {
        try
        {
            var bytes = Convert.FromHexString(value);
            if (bytes.Length != KeySize)
            {
                throw new InvalidDataException(Localizer.Instance.T("IdentityFieldInvalidLength", label));
            }

            return bytes;
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException(Localizer.Instance.T("IdentityFieldMalformed", label), exception);
        }
    }

    private static void ValidatePassword(string password)
    {
        if (password is null || password.Length is < 12 or > 1024)
        {
            throw new ArgumentException("Use a backup password with 12-1024 characters.", nameof(password));
        }
    }

    private static byte[] DecodeBase64(string value, int minimumLength, string field)
    {
        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(value);
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException(Localizer.Instance.T("BackupFieldInvalid", field), exception);
        }

        if (decoded.Length < minimumLength
            || ((field is "salt" or "nonce" or "authentication tag") && decoded.Length != minimumLength))
        {
            throw new InvalidDataException(Localizer.Instance.T("BackupFieldInvalidLength", field));
        }

        return decoded;
    }

    private sealed class IdentityDocument
    {
        public int Version { get; set; }
        public string DisplayName { get; set; } = string.Empty;
        public string IdentityPublicKey { get; set; } = string.Empty;
        public string IdentityPrivateKey { get; set; } = string.Empty;
        public string NostrPublicKey { get; set; } = string.Empty;
        public string NostrPrivateKey { get; set; } = string.Empty;
    }

    private sealed class EncryptedBackup
    {
        public int Version { get; set; }
        public int Iterations { get; set; }
        public string Salt { get; set; } = string.Empty;
        public string Nonce { get; set; } = string.Empty;
        public string Ciphertext { get; set; } = string.Empty;
        public string Tag { get; set; } = string.Empty;
    }
}
