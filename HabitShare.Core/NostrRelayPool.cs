using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HabitShare.Core;

public sealed record NostrRelayResult(Uri Relay, bool Accepted, string? Message);

public sealed record NostrRelayFetchResult(
    IReadOnlyList<NostrEvent> Events,
    IReadOnlyList<NostrRelayResult> Relays);

public sealed class NostrRelayPool
{
    private const int MaximumFrameBytes = 1_700_000;
    private const int MaximumReturnedEvents = 500;
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(15);
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
    private readonly Uri[] _relays;

    public static IReadOnlyList<Uri> DefaultRelays { get; } =
    [
        new Uri("wss://relay.damus.io"),
        new Uri("wss://nos.lol"),
        new Uri("wss://relay.primal.net")
    ];

    public NostrRelayPool(IEnumerable<Uri>? relays = null)
    {
        _relays = (relays ?? DefaultRelays)
            .Select(ValidateRelay)
            .Distinct()
            .ToArray();
        if (_relays.Length is < 1 or > 8)
        {
            throw new ArgumentException("Configure between one and eight Nostr relays.", nameof(relays));
        }
    }

    public async Task<IReadOnlyList<NostrRelayResult>> PublishAsync(
        NostrEvent nostrEvent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(nostrEvent);
        if (!NostrEventCodec.Verify(nostrEvent))
        {
            throw new CryptographicException("Refusing to publish an invalid Nostr event.");
        }

        var tasks = _relays.Select(relay => PublishToRelayAsync(relay, nostrEvent, cancellationToken));
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        if (!results.Any(result => result.Accepted))
        {
            throw new AggregateException(
                "No configured Nostr relay accepted the event.",
                results.Select(result => new IOException($"{result.Relay}: {result.Message ?? "rejected"}")));
        }

        return results;
    }

    public async Task<NostrRelayFetchResult> FetchEventsAsync(
        string tagName,
        string tagValue,
        IReadOnlyCollection<int> kinds,
        long? since = null,
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tagName);
        ArgumentException.ThrowIfNullOrWhiteSpace(tagValue);
        ArgumentNullException.ThrowIfNull(kinds);
        if (tagName.Length != 1
            || !char.IsAsciiLetter(tagName[0])
            || tagValue.Length > 4_096
            || kinds.Count is < 1 or > 20
            || kinds.Any(kind => kind < 0)
            || since < 0
            || limit is < 1 or > MaximumReturnedEvents)
        {
            throw new ArgumentException("The Nostr filter contains unsupported values.");
        }

        var tasks = _relays.Select(relay => FetchFromRelayAsync(
            relay,
            tagName,
            tagValue,
            kinds.Distinct().ToArray(),
            since,
            limit,
            cancellationToken));
        var relayResults = await Task.WhenAll(tasks).ConfigureAwait(false);
        var successes = relayResults.Where(result => result.Accepted).ToArray();
        if (successes.Length == 0)
        {
            throw new AggregateException(
                "No configured Nostr relay returned a completed query.",
                relayResults.Select(result => new IOException($"{result.Relay}: {result.Message ?? "query failed"}")));
        }

        var events = successes
            .SelectMany(result => result.Events)
            .DistinctBy(nostrEvent => nostrEvent.Id, StringComparer.Ordinal)
            .OrderBy(nostrEvent => nostrEvent.CreatedAt)
            .ToArray();
        return new NostrRelayFetchResult(events, relayResults.Select(result => result.Result).ToArray());
    }

    private static async Task<RelayFetchResult> FetchFromRelayAsync(
        Uri relay,
        string tagName,
        string tagValue,
        int[] kinds,
        long? since,
        int limit,
        CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(OperationTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var events = new Dictionary<string, NostrEvent>(StringComparer.Ordinal);
        try
        {
            using var socket = new ClientWebSocket();
            await socket.ConnectAsync(relay, linked.Token).ConfigureAwait(false);
            var subscriptionId = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
            var filter = new Dictionary<string, object?>
            {
                ["kinds"] = kinds,
                ["limit"] = limit,
                [$"#{tagName}"] = new[] { tagValue }
            };
            if (since is not null)
            {
                filter["since"] = since.Value;
            }

            var request = JsonSerializer.SerializeToUtf8Bytes<object?[]>(["REQ", subscriptionId, filter]);
            await SendTextAsync(socket, request, linked.Token).ConfigureAwait(false);
            while (true)
            {
                var frame = await ReceiveTextAsync(socket, linked.Token).ConfigureAwait(false);
                if (frame is null)
                {
                    throw new IOException("The relay closed the query before sending EOSE.");
                }

                using var document = JsonDocument.Parse(frame);
                var message = document.RootElement;
                if (message.ValueKind != JsonValueKind.Array
                    || message.GetArrayLength() < 2
                    || message[0].ValueKind != JsonValueKind.String
                    || message[1].ValueKind != JsonValueKind.String)
                {
                    throw new InvalidDataException("The relay returned an invalid Nostr message.");
                }

                var messageType = message[0].GetString();
                if (messageType == "EOSE")
                {
                    if (message.GetArrayLength() != 2 || message[1].GetString() != subscriptionId)
                    {
                        throw new InvalidDataException("The relay returned an invalid EOSE message.");
                    }

                    return new RelayFetchResult(
                        relay,
                        new NostrRelayResult(relay, true, null),
                        events.Values.ToArray());
                }

                if (messageType == "EVENT")
                {
                    if (message.GetArrayLength() != 3 || message[2].ValueKind != JsonValueKind.Object)
                    {
                        throw new InvalidDataException("The relay returned an invalid EVENT message.");
                    }

                    if (message[1].GetString() != subscriptionId)
                    {
                        continue;
                    }

                    var nostrEvent = message[2].Deserialize<NostrEvent>()
                        ?? throw new InvalidDataException("The relay returned an empty Nostr event.");
                    if (!NostrEventCodec.Verify(nostrEvent))
                    {
                        throw new CryptographicException("The relay returned an event with an invalid signature.");
                    }

                    if (!kinds.Contains(nostrEvent.Kind)
                        || (since is not null && nostrEvent.CreatedAt < since.Value)
                        || !nostrEvent.Tags.Any(tag => tag.Length >= 2
                            && string.Equals(tag[0], tagName, StringComparison.Ordinal)
                            && string.Equals(tag[1], tagValue, StringComparison.Ordinal)))
                    {
                        throw new InvalidDataException("The relay returned an event outside the requested filter.");
                    }

                    events.TryAdd(nostrEvent.Id, nostrEvent);
                    if (events.Count >= limit)
                    {
                        return new RelayFetchResult(
                            relay,
                            new NostrRelayResult(relay, true, $"Result capped at {limit} events."),
                            events.Values.ToArray());
                    }
                }

                if (messageType == "CLOSED" && message.GetArrayLength() >= 3
                    && message[1].ValueKind == JsonValueKind.String
                    && message[1].GetString() == subscriptionId)
                {
                    var reason = message[2].ValueKind == JsonValueKind.String ? message[2].GetString() : "closed";
                    throw new IOException($"The relay closed the subscription: {reason}");
                }

                if (messageType == "AUTH")
                {
                    throw new IOException("The relay requires authentication, which is not supported.");
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new RelayFetchResult(
                relay,
                new NostrRelayResult(relay, false, "The relay query timed out."),
                Array.Empty<NostrEvent>());
        }
        catch (Exception exception) when (exception is WebSocketException
            or IOException
            or InvalidDataException
            or CryptographicException
            or JsonException
            or DecoderFallbackException)
        {
            return new RelayFetchResult(relay, new NostrRelayResult(relay, false, exception.Message), Array.Empty<NostrEvent>());
        }
    }

    private static async Task<NostrRelayResult> PublishToRelayAsync(
        Uri relay,
        NostrEvent nostrEvent,
        CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(OperationTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            using var socket = new ClientWebSocket();
            await socket.ConnectAsync(relay, linked.Token).ConfigureAwait(false);
            var request = JsonSerializer.SerializeToUtf8Bytes<object?[]>(["EVENT", nostrEvent]);
            await SendTextAsync(socket, request, linked.Token).ConfigureAwait(false);
            while (true)
            {
                var frame = await ReceiveTextAsync(socket, linked.Token).ConfigureAwait(false);
                if (frame is null)
                {
                    throw new IOException("The relay closed before acknowledging the event.");
                }

                using var document = JsonDocument.Parse(frame);
                var message = document.RootElement;
                if (message.ValueKind != JsonValueKind.Array || message.GetArrayLength() == 0
                    || message[0].ValueKind != JsonValueKind.String)
                {
                    throw new InvalidDataException("The relay returned an invalid Nostr message.");
                }

                if (message[0].GetString() != "OK")
                {
                    continue;
                }

                if (message.GetArrayLength() < 3
                    || message[1].ValueKind != JsonValueKind.String
                    || message[2].ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    throw new InvalidDataException("The relay returned an invalid event acknowledgement.");
                }

                if (message[1].GetString() != nostrEvent.Id)
                {
                    continue;
                }

                var accepted = message[2].ValueKind == JsonValueKind.True;
                var reason = message.GetArrayLength() > 3 && message[3].ValueKind == JsonValueKind.String
                    ? message[3].GetString()
                    : null;
                return new NostrRelayResult(relay, accepted, reason);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new NostrRelayResult(relay, false, "The relay publish timed out.");
        }
        catch (Exception exception) when (exception is WebSocketException
            or IOException
            or InvalidDataException
            or JsonException
            or DecoderFallbackException)
        {
            return new NostrRelayResult(relay, false, exception.Message);
        }
    }

    private static async Task SendTextAsync(ClientWebSocket socket, byte[] payload, CancellationToken cancellationToken)
    {
        if (payload.Length > MaximumFrameBytes)
        {
            throw new InvalidDataException("The outbound relay frame exceeds the size limit.");
        }

        await socket.SendAsync(payload, WebSocketMessageType.Text, true, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string?> ReceiveTextAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[8_192];
        using var content = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            if (result.MessageType != WebSocketMessageType.Text
                || content.Length + result.Count > MaximumFrameBytes)
            {
                throw new InvalidDataException("The relay frame is binary or exceeds the size limit.");
            }

            content.Write(buffer, 0, result.Count);
        }
        while (!result.EndOfMessage);

        return StrictUtf8.GetString(content.GetBuffer(), 0, (int)content.Length);
    }

    private static Uri ValidateRelay(Uri relay)
    {
        ArgumentNullException.ThrowIfNull(relay);
        if (!relay.IsAbsoluteUri
            || (relay.Scheme != "wss" && !(relay.Scheme == "ws" && relay.IsLoopback))
            || !string.IsNullOrEmpty(relay.UserInfo)
            || !string.IsNullOrEmpty(relay.Fragment))
        {
            throw new ArgumentException("Nostr relays must use wss://, or ws:// on loopback only.", nameof(relay));
        }

        return relay;
    }

    private sealed record RelayFetchResult(
        Uri Relay,
        NostrRelayResult Result,
        IReadOnlyList<NostrEvent> Events)
    {
        public bool Accepted => Result.Accepted;
        public string? Message => Result.Message;
    }
}
