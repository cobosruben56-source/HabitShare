using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace HabitShare.Core;

public static class Nip44V2
{
    private const int NonceSize = 32;
    private const int Version = 2;
    private const int MaximumPlaintextSize = 1_048_576;
    private const int MaximumPayloadSize = 1_500_000;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static string Encrypt(LocalIdentityStore identityStore, string recipientPublicKey, string plaintext)
    {
        ArgumentNullException.ThrowIfNull(identityStore);
        ArgumentNullException.ThrowIfNull(plaintext);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        byte[]? conversationKey = null;
        try
        {
            conversationKey = identityStore.DeriveNip44ConversationKey(recipientPublicKey);
            return Encrypt(conversationKey, plaintext, nonce);
        }
        finally
        {
            if (conversationKey is not null)
            {
                CryptographicOperations.ZeroMemory(conversationKey);
            }

            CryptographicOperations.ZeroMemory(nonce);
        }
    }

    public static string Decrypt(LocalIdentityStore identityStore, NostrEvent signedEvent)
    {
        ArgumentNullException.ThrowIfNull(identityStore);
        ArgumentNullException.ThrowIfNull(signedEvent);
        if (!NostrEventCodec.Verify(signedEvent))
        {
            throw new CryptographicException("The Nostr event signature is invalid.");
        }

        var recipientPublicKey = identityStore.GetOrCreate().NostrPublicKey;
        if (!signedEvent.Tags.Any(tag => tag.Length >= 2
            && string.Equals(tag[0], "p", StringComparison.Ordinal)
            && string.Equals(tag[1], recipientPublicKey, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("The signed Nostr event is not addressed to this identity.");
        }

        return DecryptPayload(identityStore, signedEvent.PubKey, signedEvent.Content);
    }

    private static string DecryptPayload(LocalIdentityStore identityStore, string senderPublicKey, string payload)
    {
        if (payload.StartsWith('#'))
        {
            throw new NotSupportedException("This NIP-44 payload uses an unsupported encoding.");
        }

        if (payload.Length < 132 || payload.Length > MaximumPayloadSize)
        {
            throw new InvalidDataException("The NIP-44 payload length is outside the supported range.");
        }

        if (payload.Any(character => !IsBase64Character(character)))
        {
            throw new InvalidDataException("The NIP-44 payload is not valid base64.");
        }

        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(payload);
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException("The NIP-44 payload is not valid base64.", exception);
        }

        if (decoded.Length < 99)
        {
            throw new InvalidDataException("The NIP-44 payload is too short.");
        }

        if (decoded[0] != Version)
        {
            throw new NotSupportedException($"NIP-44 payload version {decoded[0]} is not supported.");
        }

        var nonce = decoded.AsSpan(1, NonceSize);
        var ciphertext = decoded.AsSpan(1 + NonceSize, decoded.Length - 1 - NonceSize - 32);
        var suppliedMac = decoded.AsSpan(decoded.Length - 32, 32);
        var conversationKey = identityStore.DeriveNip44ConversationKey(senderPublicKey);
        var messageKeys = ExpandMessageKeys(conversationKey, nonce);
        try
        {
            var macInput = new byte[nonce.Length + ciphertext.Length];
            nonce.CopyTo(macInput);
            ciphertext.CopyTo(macInput.AsSpan(nonce.Length));
            var expectedMac = HMACSHA256.HashData(messageKeys.AsSpan(44, 32), macInput);
            CryptographicOperations.ZeroMemory(macInput);
            if (!CryptographicOperations.FixedTimeEquals(expectedMac, suppliedMac))
            {
                CryptographicOperations.ZeroMemory(expectedMac);
                throw new CryptographicException("The NIP-44 authentication check failed.");
            }

            CryptographicOperations.ZeroMemory(expectedMac);
            var padded = ChaCha20.Transform(
                ciphertext,
                messageKeys.AsSpan(0, 32),
                messageKeys.AsSpan(32, 12));
            try
            {
                var plaintextBytes = Unpad(padded);
                try
                {
                    return StrictUtf8.GetString(plaintextBytes);
                }
                catch (DecoderFallbackException exception)
                {
                    throw new InvalidDataException("The NIP-44 plaintext is not valid UTF-8.", exception);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(plaintextBytes);
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(padded);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(conversationKey);
            CryptographicOperations.ZeroMemory(messageKeys);
            CryptographicOperations.ZeroMemory(decoded);
        }
    }

    internal static string Encrypt(byte[] conversationKey, string plaintext, byte[] nonce)
    {
        if (conversationKey.Length != 32 || nonce.Length != NonceSize)
        {
            throw new ArgumentException("NIP-44 conversation keys and nonces must be 32 bytes.");
        }

        var plaintextBytes = StrictUtf8.GetBytes(plaintext);
        if (plaintextBytes.Length is < 1 or > MaximumPlaintextSize)
        {
            CryptographicOperations.ZeroMemory(plaintextBytes);
            throw new ArgumentOutOfRangeException(nameof(plaintext), "NIP-44 plaintext must be 1 byte to 1 MiB.");
        }

        var padded = Pad(plaintextBytes);
        CryptographicOperations.ZeroMemory(plaintextBytes);
        var messageKeys = ExpandMessageKeys(conversationKey, nonce);
        try
        {
            var ciphertext = ChaCha20.Transform(
                padded,
                messageKeys.AsSpan(0, 32),
                messageKeys.AsSpan(32, 12));
            CryptographicOperations.ZeroMemory(padded);

            var macInput = new byte[nonce.Length + ciphertext.Length];
            nonce.CopyTo(macInput, 0);
            ciphertext.CopyTo(macInput, nonce.Length);
            var mac = HMACSHA256.HashData(messageKeys.AsSpan(44, 32), macInput);
            CryptographicOperations.ZeroMemory(macInput);

            var payload = new byte[1 + nonce.Length + ciphertext.Length + mac.Length];
            payload[0] = Version;
            nonce.CopyTo(payload, 1);
            ciphertext.CopyTo(payload, 1 + nonce.Length);
            mac.CopyTo(payload, payload.Length - mac.Length);
            CryptographicOperations.ZeroMemory(ciphertext);
            CryptographicOperations.ZeroMemory(mac);
            return Convert.ToBase64String(payload);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(messageKeys);
        }
    }

    internal static byte[] HkdfExtract(ReadOnlySpan<byte> inputKeyMaterial, ReadOnlySpan<byte> salt)
        => HMACSHA256.HashData(salt, inputKeyMaterial);

    internal static byte[] ExpandMessageKeys(ReadOnlySpan<byte> conversationKey, ReadOnlySpan<byte> nonce)
    {
        if (conversationKey.Length != 32 || nonce.Length != NonceSize)
        {
            throw new ArgumentException("NIP-44 conversation keys and nonces must be 32 bytes.");
        }

        var output = new byte[76];
        var previousBlock = Array.Empty<byte>();
        var offset = 0;
        byte counter = 1;
        while (offset < output.Length)
        {
            var input = new byte[previousBlock.Length + nonce.Length + 1];
            previousBlock.CopyTo(input, 0);
            nonce.CopyTo(input.AsSpan(previousBlock.Length));
            input[^1] = counter++;
            var nextBlock = HMACSHA256.HashData(conversationKey, input);
            CryptographicOperations.ZeroMemory(input);
            if (previousBlock.Length != 0)
            {
                CryptographicOperations.ZeroMemory(previousBlock);
            }

            previousBlock = nextBlock;
            var copied = Math.Min(nextBlock.Length, output.Length - offset);
            nextBlock.AsSpan(0, copied).CopyTo(output.AsSpan(offset));
            offset += copied;
        }

        CryptographicOperations.ZeroMemory(previousBlock);
        return output;
    }

    private static byte[] Pad(ReadOnlySpan<byte> plaintext)
    {
        var prefixSize = plaintext.Length < 65_536 ? 2 : 6;
        var paddedLength = CalculatePaddedLength(plaintext.Length);
        var result = new byte[prefixSize + paddedLength];
        if (prefixSize == 2)
        {
            BinaryPrimitives.WriteUInt16BigEndian(result, (ushort)plaintext.Length);
        }
        else
        {
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(2), (uint)plaintext.Length);
        }

        plaintext.CopyTo(result.AsSpan(prefixSize));
        return result;
    }

    private static byte[] Unpad(ReadOnlySpan<byte> padded)
    {
        if (padded.Length < 34)
        {
            throw new InvalidDataException("The NIP-44 plaintext is too short.");
        }

        var shortLength = BinaryPrimitives.ReadUInt16BigEndian(padded);
        var prefixSize = shortLength == 0 ? 6 : 2;
        ulong plaintextLength = shortLength == 0
            ? BinaryPrimitives.ReadUInt32BigEndian(padded.Slice(2, 4))
            : shortLength;
        if (plaintextLength is < 1 or > MaximumPlaintextSize
            || CalculatePaddedLength((int)plaintextLength) != padded.Length - prefixSize
            || plaintextLength > (ulong)(padded.Length - prefixSize))
        {
            throw new InvalidDataException("The NIP-44 plaintext padding is invalid.");
        }

        var plaintext = padded.Slice(prefixSize, (int)plaintextLength);
        var padding = padded[(prefixSize + (int)plaintextLength)..];
        foreach (var value in padding)
        {
            if (value != 0)
            {
                throw new InvalidDataException("The NIP-44 padding contains nonzero bytes.");
            }
        }

        return plaintext.ToArray();
    }

    private static int CalculatePaddedLength(int plaintextLength)
    {
        if (plaintextLength is < 1 or > MaximumPlaintextSize)
        {
            throw new InvalidDataException("The NIP-44 plaintext length is invalid.");
        }

        if (plaintextLength <= 32)
        {
            return 32;
        }

        long nextPower = 1;
        while (nextPower < plaintextLength)
        {
            nextPower <<= 1;
        }

        var chunkSize = nextPower <= 256 ? 32 : nextPower / 8;
        var result = chunkSize * (((long)plaintextLength - 1) / chunkSize + 1);
        if (result > int.MaxValue)
        {
            throw new InvalidDataException("The NIP-44 padded plaintext is too large.");
        }

        return (int)result;
    }

    private static bool IsBase64Character(char character)
        => character is >= 'A' and <= 'Z'
            or >= 'a' and <= 'z'
            or >= '0' and <= '9'
            or '+' or '/' or '=';

    private static class ChaCha20
    {
        private static ReadOnlySpan<uint> Constants =>
        [
            0x61707865, 0x3320646e, 0x79622d32, 0x6b206574
        ];

        public static byte[] Transform(ReadOnlySpan<byte> input, ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce)
        {
            if (key.Length != 32 || nonce.Length != 12)
            {
                throw new ArgumentException("ChaCha20 requires a 32-byte key and a 12-byte nonce.");
            }

            var output = new byte[input.Length];
            var initial = new uint[16];
            Constants.CopyTo(initial);
            for (var i = 0; i < 8; i++)
            {
                initial[4 + i] = BinaryPrimitives.ReadUInt32LittleEndian(key.Slice(i * 4, 4));
            }

            initial[12] = 0;
            for (var i = 0; i < 3; i++)
            {
                initial[13 + i] = BinaryPrimitives.ReadUInt32LittleEndian(nonce.Slice(i * 4, 4));
            }

            Span<byte> blockBytes = stackalloc byte[64];
            var offset = 0;
            while (offset < input.Length)
            {
                var state = (uint[])initial.Clone();
                for (var round = 0; round < 10; round++)
                {
                    QuarterRound(ref state[0], ref state[4], ref state[8], ref state[12]);
                    QuarterRound(ref state[1], ref state[5], ref state[9], ref state[13]);
                    QuarterRound(ref state[2], ref state[6], ref state[10], ref state[14]);
                    QuarterRound(ref state[3], ref state[7], ref state[11], ref state[15]);
                    QuarterRound(ref state[0], ref state[5], ref state[10], ref state[15]);
                    QuarterRound(ref state[1], ref state[6], ref state[11], ref state[12]);
                    QuarterRound(ref state[2], ref state[7], ref state[8], ref state[13]);
                    QuarterRound(ref state[3], ref state[4], ref state[9], ref state[14]);
                }

                for (var i = 0; i < state.Length; i++)
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(blockBytes.Slice(i * 4, 4), state[i] + initial[i]);
                }

                var count = Math.Min(blockBytes.Length, input.Length - offset);
                for (var i = 0; i < count; i++)
                {
                    output[offset + i] = (byte)(input[offset + i] ^ blockBytes[i]);
                }

                CryptographicOperations.ZeroMemory(System.Runtime.InteropServices.MemoryMarshal.AsBytes(state.AsSpan()));
                offset += count;
                initial[12] = checked(initial[12] + 1);
            }

            CryptographicOperations.ZeroMemory(System.Runtime.InteropServices.MemoryMarshal.AsBytes(initial.AsSpan()));
            CryptographicOperations.ZeroMemory(blockBytes);
            return output;
        }

        private static void QuarterRound(ref uint a, ref uint b, ref uint c, ref uint d)
        {
            a = unchecked(a + b);
            d = BitOperations.RotateLeft(d ^ a, 16);
            c = unchecked(c + d);
            b = BitOperations.RotateLeft(b ^ c, 12);
            a = unchecked(a + b);
            d = BitOperations.RotateLeft(d ^ a, 8);
            c = unchecked(c + d);
            b = BitOperations.RotateLeft(b ^ c, 7);
        }
    }
}
