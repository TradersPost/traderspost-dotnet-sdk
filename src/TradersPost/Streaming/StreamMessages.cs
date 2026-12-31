#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using TradersPost.Model;

namespace TradersPost.Streaming;

/// <summary>The endpoint of a stream: market data (<c>quotes</c> and <c>bars</c>), trading (<c>orders</c> and <c>positions</c>) or app events (such as <c>signals</c> and <c>trades</c>).</summary>
public enum StreamEndpoint
{
    /// <summary>Quotes and bars.</summary>
    Market,

    /// <summary>Orders and positions.</summary>
    Trading,

    /// <summary>App events of the TradersPost account.</summary>
    Events,
}

/// <summary>
/// A message of a stream. Decimals are strings, as in REST. <see cref="Raw"/> is the whole JSON frame, whatever this version understands of it:
/// a message type or a field the SDK does not know is never an error (an unknown type is an <see cref="UnknownMessage"/>).
/// </summary>
/// <param name="Endpoint">The endpoint the message arrived on.</param>
/// <param name="Raw">The JSON of the message.</param>
public abstract record StreamMessage(StreamEndpoint Endpoint, JsonElement Raw)
{
    /// <summary>The <c>type</c> of the message as the API writes it.</summary>
    public string Type => this.Raw.ValueKind == JsonValueKind.Object && this.Raw.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String ? type.GetString() ?? string.Empty : string.Empty;

    /// <summary>When the server sent the message, when it says.</summary>
    public DateTimeOffset? Timestamp => this.Raw.ValueKind == JsonValueKind.Object && this.Raw.TryGetProperty("ts", out var ts) && ts.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(ts.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var moment) ? moment : null;
}

/// <summary>An account as <c>hello</c>, <c>subscribed</c> and <c>access.changed</c> list it.</summary>
/// <param name="ConnectionAccountId">The id of the connection account.</param>
/// <param name="Mode">Paper or live.</param>
/// <param name="BrokerSlug">The broker the user sees.</param>
/// <param name="PlatformBrokerSlug">The platform that carries the stream (the same as the broker when none other does).</param>
public sealed record StreamAccountKey(string ConnectionAccountId, TradingMode Mode, string BrokerSlug, string PlatformBrokerSlug);

/// <summary>An account a socket may stream, with the channels this endpoint carries for it (empty when none).</summary>
/// <param name="Account">The account.</param>
/// <param name="Channels">The channels.</param>
public sealed record StreamAccountInfo(StreamAccountKey Account, IReadOnlyList<StreamChannel> Channels);

/// <summary>Whose a message is: a broker account (the first four are set), a market data source (<see cref="Source"/> is set) or your TradersPost account (<see cref="AccountId"/> is set). The others are null.</summary>
/// <param name="ConnectionAccountId">The id of the connection account.</param>
/// <param name="Mode">Paper or live.</param>
/// <param name="BrokerSlug">The broker the user sees.</param>
/// <param name="PlatformBrokerSlug">The platform that carries the stream (the same as the broker when none other does).</param>
/// <param name="Source">The id of the market data source (<c>massive</c>).</param>
/// <param name="AccountId">The id of the TradersPost account.</param>
public sealed record StreamContext(string? ConnectionAccountId, TradingMode? Mode, string? BrokerSlug, string? PlatformBrokerSlug, string? Source, string? AccountId);

/// <summary>A symbol a subscription refused.</summary>
/// <param name="Symbol">The symbol as it was sent.</param>
/// <param name="Code">Why (<c>invalid_symbol</c>).</param>
public sealed record RejectedSymbol(string Symbol, string Code);

/// <summary>The state of one account or source of a subscription.</summary>
/// <param name="Account">The account, null for a source.</param>
/// <param name="SourceId">The source id, null for an account.</param>
/// <param name="Active">True when it is <c>active</c>, false when it is <c>unavailable</c>.</param>
/// <param name="Reason">Why it is unavailable.</param>
public sealed record SubscribedTarget(StreamAccountKey? Account, string? SourceId, bool Active, StreamFailureReason? Reason);

/// <summary>The first message of a socket. After it the stream subscribes, so <see cref="Accounts"/> and <see cref="Sources"/> say what may be subscribed.</summary>
public sealed record HelloMessage(StreamEndpoint Endpoint, JsonElement Raw, string SessionId, DateTimeOffset ExpiresAt, TimeSpan HeartbeatInterval, IReadOnlyList<StreamAccountInfo> Accounts, IReadOnlyList<string> Sources) : StreamMessage(Endpoint, Raw);

/// <summary>The answer to a subscribe: keep <see cref="SubscriptionId"/> for <c>modify</c>, <c>unsubscribe</c> and <c>resync</c>.</summary>
public sealed record SubscribedMessage(StreamEndpoint Endpoint, JsonElement Raw, string? Id, string SubscriptionId, IReadOnlyList<StreamChannel> Channels, IReadOnlyList<SubscribedTarget> Targets, IReadOnlyList<RejectedSymbol> RejectedSymbols) : StreamMessage(Endpoint, Raw);

/// <summary>A subscription ended (the answer to an unsubscribe, or the server ended it: then <see cref="Id"/> is null).</summary>
public sealed record UnsubscribedMessage(StreamEndpoint Endpoint, JsonElement Raw, string? Id, string SubscriptionId) : StreamMessage(Endpoint, Raw);

/// <summary>The answer to a modify.</summary>
public sealed record ModifiedMessage(StreamEndpoint Endpoint, JsonElement Raw, string? Id, string SubscriptionId, IReadOnlyList<RejectedSymbol> RejectedSymbols) : StreamMessage(Endpoint, Raw);

/// <summary>The session was renewed. The stream does this by itself.</summary>
public sealed record ReauthorizedMessage(StreamEndpoint Endpoint, JsonElement Raw, DateTimeOffset ExpiresAt) : StreamMessage(Endpoint, Raw);

/// <summary>The answer to a ping.</summary>
public sealed record PongMessage(StreamEndpoint Endpoint, JsonElement Raw, string? Id) : StreamMessage(Endpoint, Raw);

/// <summary>What a <c>quote</c> message carries.</summary>
/// <param name="Quote">The quote, in the shape REST uses.</param>
public sealed record QuoteData(Quote Quote);

/// <summary>The latest quote of a symbol (conflated). <see cref="Context"/> says where it came from, and <see cref="OccurredAt"/> is null when the source gives no time.</summary>
public sealed record QuoteMessage(StreamEndpoint Endpoint, JsonElement Raw, IReadOnlyList<string> Subscriptions, StreamContext Context, StreamChannel Channel, string? Event, DateTimeOffset? OccurredAt, QuoteData Data) : StreamMessage(Endpoint, Raw);

/// <summary>What a <c>bar</c> message carries.</summary>
/// <param name="Bar">The bar, in the shape REST uses, with its series.</param>
public sealed record BarData(StreamBar Bar);

/// <summary>
/// A candlestick bar, forming or closed. <see cref="Context"/> says where it came from. It is the whole bar: replace the one you hold with the same time. A closed bar can be sent
/// again, corrected. Bars missed while disconnected are not sent again: read them with <c>client.Bars</c> after a <see cref="SubscribedMessage"/>.
/// </summary>
public sealed record BarMessage(StreamEndpoint Endpoint, JsonElement Raw, IReadOnlyList<string> Subscriptions, StreamContext Context, StreamChannel Channel, string? Event, DateTimeOffset? OccurredAt, BarData Data) : StreamMessage(Endpoint, Raw);

/// <summary>The execution that caused an order change.</summary>
/// <param name="ExecutionId">The broker's id of the execution, null when it gives none.</param>
/// <param name="Quantity">How much this fill filled, a decimal string.</param>
/// <param name="Price">The price of this fill, a decimal string.</param>
public sealed record StreamFill(string? ExecutionId, string Quantity, string Price);

/// <summary>What an <c>order</c> message carries: the order after a change, with the fill that caused it.</summary>
/// <param name="Order">The complete order, in the shape REST uses.</param>
/// <param name="Fill">The execution that caused the change, null when the change filled nothing.</param>
public sealed record OrderData(Order Order, StreamFill? Fill);

/// <summary>An order changed. <see cref="OccurredAt"/> is null when the broker gives no time.</summary>
public sealed record OrderMessage(StreamEndpoint Endpoint, JsonElement Raw, IReadOnlyList<string> Subscriptions, StreamContext Context, StreamChannel Channel, OrderEvent Event, DateTimeOffset? OccurredAt, long Seq, OrderData Data) : StreamMessage(Endpoint, Raw);

/// <summary>The size of a position after a change.</summary>
/// <param name="Symbol">The symbol.</param>
/// <param name="AssetClass">The asset class as the API writes it.</param>
/// <param name="Side">long or short.</param>
/// <param name="Quantity">A decimal string, negative for a short.</param>
/// <param name="Closed">True when the position is gone.</param>
/// <param name="AverageEntryPrice">A decimal string, null when the broker does not say.</param>
public sealed record PositionChange(string Symbol, string? AssetClass, string Side, string Quantity, bool Closed, string? AverageEntryPrice);

/// <summary>What a <c>position</c> message carries.</summary>
/// <param name="Position">The position after the change.</param>
public sealed record PositionData(PositionChange Position);

/// <summary>A change to one position. <see cref="OccurredAt"/> is null when the broker gives no time.</summary>
public sealed record PositionMessage(StreamEndpoint Endpoint, JsonElement Raw, IReadOnlyList<string> Subscriptions, StreamContext Context, StreamChannel Channel, string? Event, DateTimeOffset? OccurredAt, long Seq, PositionData Data) : StreamMessage(Endpoint, Raw);

/// <summary>What a <c>snapshot</c> message carries: the list its channel names. The other one is empty.</summary>
/// <param name="Orders">The orders of this chunk, when the channel is <c>orders</c>.</param>
/// <param name="Positions">The positions of this chunk, when the channel is <c>positions</c>.</param>
public sealed record SnapshotData(IReadOnlyList<Order> Orders, IReadOnlyList<Position> Positions);

/// <summary>The whole state of the orders or the positions of an account (or a chunk of it: it is whole when <see cref="Parts"/> chunks arrived). Replace what you hold.</summary>
public sealed record SnapshotMessage(StreamEndpoint Endpoint, JsonElement Raw, IReadOnlyList<string> Subscriptions, StreamContext Context, StreamChannel Channel, string? Event, DateTimeOffset? OccurredAt, long Seq, DateTimeOffset? AsOf, SnapshotReason Reason, int Part, int Parts, SnapshotData Data) : StreamMessage(Endpoint, Raw);

/// <summary>How the upstream of a channel stands.</summary>
/// <param name="State">Whether it is working.</param>
/// <param name="Reason">Why it is not <c>open</c>, null when it is and when no reason is known.</param>
/// <param name="Since">When it entered this state, the same as <see cref="StatusMessage.OccurredAt"/>.</param>
public sealed record StreamStatus(StreamState State, StreamFailureReason? Reason, DateTimeOffset? Since);

/// <summary>What a <c>status</c> message carries.</summary>
/// <param name="Status">How the channel stands.</param>
public sealed record StatusData(StreamStatus Status);

/// <summary>
/// The upstream of a channel changed state, for whoever <see cref="Context"/> names: a broker account, a market data feed (<see cref="StreamContext.Source"/>), or your
/// TradersPost account (<see cref="StreamContext.AccountId"/>) for the app events, where those that happen while it is not <c>open</c> are not sent later. A failing broker never closes the socket.
/// </summary>
public sealed record StatusMessage(StreamEndpoint Endpoint, JsonElement Raw, IReadOnlyList<string> Subscriptions, StreamContext Context, StreamChannel Channel, string? Event, DateTimeOffset? OccurredAt, StatusData Data) : StreamMessage(Endpoint, Raw);

/// <summary>An account the credential may no longer stream.</summary>
/// <param name="ConnectionAccountId">The id of the connection account.</param>
/// <param name="Mode">Paper or live.</param>
/// <param name="Reason">Why (<c>access_removed</c>).</param>
public sealed record StreamAccessRemoved(string ConnectionAccountId, TradingMode Mode, string Reason);

/// <summary>A change of the accounts the credential may stream.</summary>
/// <param name="Added">The accounts it may stream from here on.</param>
/// <param name="Removed">The accounts it may no longer stream.</param>
/// <param name="GrantVersion">A hash of what the credential may stream: compare it for equality only.</param>
public sealed record StreamAccess(IReadOnlyList<StreamAccountInfo> Added, IReadOnlyList<StreamAccessRemoved> Removed, long GrantVersion);

/// <summary>What an <c>access.changed</c> message carries.</summary>
/// <param name="Access">What changed.</param>
public sealed record AccessData(StreamAccess Access);

/// <summary>The accounts the credential may stream changed. It is about the whole connection: <see cref="Subscriptions"/> is empty, and <see cref="Context"/> and <see cref="Channel"/> are null.</summary>
public sealed record AccessChangedMessage(StreamEndpoint Endpoint, JsonElement Raw, IReadOnlyList<string> Subscriptions, StreamContext? Context, StreamChannel? Channel, string? Event, DateTimeOffset? OccurredAt, AccessData Data) : StreamMessage(Endpoint, Raw);

/// <summary>A command was refused; the socket stays open.</summary>
public sealed record StreamErrorMessage(StreamEndpoint Endpoint, JsonElement Raw, string? Id, string Code, string Text) : StreamMessage(Endpoint, Raw)
{
    /// <summary>
    /// The subscription of the refused command, when that was a subscribe or a modify; else null. After a refused subscribe nothing arrives for it.
    /// After a refused modify it goes on, with the symbols it had before.
    /// </summary>
    public StreamSubscription? Subscription { get; init; }
}

/// <summary>The server is about to close the socket. The stream handles it (back-off, <c>reconnect_after_ms</c>); this tells you why.</summary>
public sealed record GoodbyeMessage(StreamEndpoint Endpoint, JsonElement Raw, GoodbyeReason Reason, TimeSpan? ReconnectAfter) : StreamMessage(Endpoint, Raw);

/// <summary>
/// A socket closed. <see cref="Code"/> is the WebSocket close code (1006 when the connection dropped without one). When <see cref="Reconnecting"/> is true the
/// stream opens a new session and subscribes again after <see cref="Delay"/>; when false this endpoint is finished (4410 idle with nothing subscribed, or the stream was
/// disposed) or the whole stream is about to end with a <see cref="TradersPostStreamException"/> (4400, 4403, and 4409 replaced unless
/// <see cref="StreamOptions.ReconnectWhenReplaced"/>). An endpoint only <c>SubscribeAsync</c> asked for, that the session has no address for, ends alone while
/// something else is subscribed: <see cref="Code"/> is 0 (no socket was opened), <see cref="Error"/> says why and its subscriptions are dropped.
/// </summary>
public sealed record ClosedMessage(StreamEndpoint Endpoint, JsonElement Raw, int Code, bool Reconnecting, TimeSpan Delay) : StreamMessage(Endpoint, Raw)
{
    /// <summary>What failed, when the session could not be opened or the socket could not connect (an untrusted certificate, a refused connection, or a session with no address for an endpoint that ended alone); null for a socket that was closed.</summary>
    public Exception? Error { get; init; }
}

/// <summary>A signal one of your webhooks received.</summary>
/// <param name="Id">The id of the signal.</param>
/// <param name="WebhookId">The id of the webhook.</param>
public sealed record StreamSignal(string Id, string WebhookId);

/// <summary>A trade of one of your strategy subscriptions.</summary>
/// <param name="Id">The id of the trade.</param>
/// <param name="SubscriptionId">The id of the strategy subscription.</param>
/// <param name="StrategyId">The id of the strategy.</param>
/// <param name="Status">The status of the trade as the API writes it.</param>
public sealed record StreamTrade(string Id, string SubscriptionId, string StrategyId, string Status);

/// <summary>The saved Analytics results of your TradersPost account.</summary>
/// <param name="Id">The id of the account.</param>
public sealed record StreamAnalytics(string Id);

/// <summary>What an app event carries: the object its type names, with the ids to read it from the REST API. The others are null.</summary>
/// <param name="Signal">The signal, of a <c>signal</c> message.</param>
/// <param name="Trade">The trade, of a <c>trade</c> message.</param>
/// <param name="Analytics">The results, of an <c>analytics</c> message.</param>
/// <param name="Raw">The whole JSON object, so the one of a type this version does not know can be read too.</param>
public sealed record AppEventData(StreamSignal? Signal, StreamTrade? Trade, StreamAnalytics? Analytics, JsonElement Raw);

/// <summary>
/// Something that happened on your TradersPost account (a signal received, a trade done), on the events endpoint. <see cref="StreamMessage.Type"/>,
/// <see cref="Channel"/> and <see cref="Event"/> are open: new kinds and values are added over time. Missed events are not replayed, so read
/// what you need from the REST API after connecting, and drop a repeat by its <see cref="EventId"/>.
/// </summary>
/// <param name="Endpoint">The endpoint the message arrived on.</param>
/// <param name="Raw">The JSON of the message.</param>
/// <param name="Subscriptions">The ids of the subscriptions it matched.</param>
/// <param name="Context">The TradersPost account it happened on (<see cref="StreamContext.AccountId"/>).</param>
/// <param name="Channel">The channel (<c>signals</c>, <c>trades</c>).</param>
/// <param name="Event">What happened (<c>created</c>, <c>submitted</c>, <c>rejected</c>...).</param>
/// <param name="OccurredAt">When it happened, null when the message does not say.</param>
/// <param name="EventId">The id of the event, the same when it is delivered again.</param>
/// <param name="Data">The ids to read it with, unknown keys included.</param>
public sealed record AppEventMessage(StreamEndpoint Endpoint, JsonElement Raw, IReadOnlyList<string> Subscriptions, StreamContext Context, StreamChannel Channel, string Event, DateTimeOffset? OccurredAt, string EventId, AppEventData Data) : StreamMessage(Endpoint, Raw);

/// <summary>
/// A message of a type this version does not know, or one it could not read: <see cref="StreamMessage.Raw"/> has it whole. <see cref="Problem"/> is null for a type that
/// is not known, and says what was wrong when a known type was malformed (a frame without a valid account, a field of another shape, text that is not JSON), so that an
/// order or position is never delivered with empty ids. An event of a new type can be read by its envelope, the same for every event: each part is null when the message does not have it.
/// </summary>
public sealed record UnknownMessage(StreamEndpoint Endpoint, JsonElement Raw, string? Problem = null) : StreamMessage(Endpoint, Raw)
{
    /// <summary>The ids of the subscriptions it matched, empty when it is about the whole connection.</summary>
    public IReadOnlyList<string>? Subscriptions => StreamParser.Member(this.Raw, "subscriptions", JsonValueKind.Array) == null ? null : StreamParser.Strings(this.Raw, "subscriptions");

    /// <summary>Whose event it is.</summary>
    public StreamContext? Context => StreamParser.OptionalContext(this.Raw);

    /// <summary>The channel it came on.</summary>
    public StreamChannel? Channel => StreamParser.OptionalChannel(this.Raw);

    /// <summary>What happened.</summary>
    public string? Event => StreamParser.Str(this.Raw, "event");

    /// <summary>When it happened.</summary>
    public DateTimeOffset? OccurredAt => StreamParser.Time(this.Raw, "occurred_at");

    /// <summary>The JSON object of what it is about.</summary>
    public JsonElement? Data => StreamParser.Member(this.Raw, "data", JsonValueKind.Object);
}

internal static class StreamParser
{
    internal static StreamMessage Parse(StreamEndpoint endpoint, JsonElement raw)
    {
        try
        {
            return Build(endpoint, raw) ?? new UnknownMessage(endpoint, raw);
        }
        catch (Exception exception) when (exception is JsonException or Newtonsoft.Json.JsonException or InvalidOperationException or FormatException or KeyNotFoundException or ArgumentException or InvalidCastException or OverflowException)
        {
            // A message that does not have the shape this version reads (a field changed) is passed on whole: a stream never stops for one.
            return new UnknownMessage(endpoint, raw, exception.Message);
        }
    }

    private static StreamMessage? Build(StreamEndpoint endpoint, JsonElement raw)
    {
        if (raw.ValueKind != JsonValueKind.Object || !raw.TryGetProperty("type", out var typeElement) || typeElement.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        switch (typeElement.GetString())
        {
            case "hello":
                return new HelloMessage(endpoint, raw, Str(raw, "session_id") ?? string.Empty, Time(raw, "expires_at") ?? DateTimeOffset.MaxValue, TimeSpan.FromMilliseconds(Long(raw, "heartbeat_interval_ms") ?? 25000), Accounts(raw, "accounts"), Array(raw, "sources").Select(source => Str(source, "source") ?? string.Empty).ToList());
            case "subscribed":
                return new SubscribedMessage(endpoint, raw, Str(raw, "id"), Str(raw, "subscription_id") ?? string.Empty, Channels(raw, "channels"), Array(raw, "accounts").Where(IsAccount).Select(Target).Concat(Array(raw, "sources").Select(Target)).ToList(), Rejected(raw));
            case "unsubscribed":
                return new UnsubscribedMessage(endpoint, raw, Str(raw, "id"), Str(raw, "subscription_id") ?? string.Empty);
            case "modified":
                return new ModifiedMessage(endpoint, raw, Str(raw, "id"), Str(raw, "subscription_id") ?? string.Empty, Rejected(raw));
            case "reauthorized":
                return new ReauthorizedMessage(endpoint, raw, Time(raw, "expires_at") ?? DateTimeOffset.MaxValue);
            case "pong":
                return new PongMessage(endpoint, raw, Str(raw, "id"));
            case "quote":
                return new QuoteMessage(endpoint, raw, Strings(raw, "subscriptions"), Context(raw, "source"), Channel(raw), Str(raw, "event"), Time(raw, "occurred_at"), new QuoteData(Model<Quote>(Data(raw, "quote"))));
            case "bar":
                return new BarMessage(endpoint, raw, Strings(raw, "subscriptions"), Context(raw, "source"), Channel(raw), Str(raw, "event"), Time(raw, "occurred_at"), new BarData(Bar(Data(raw, "bar"))));
            case "order":
                return new OrderMessage(endpoint, raw, Strings(raw, "subscriptions"), Context(raw), Channel(raw), new OrderEvent(Str(raw, "event") ?? string.Empty), Time(raw, "occurred_at"), Long(raw, "seq") ?? 0, Update(raw));
            case "position":
                var position = Data(raw, "position");

                return new PositionMessage(endpoint, raw, Strings(raw, "subscriptions"), Context(raw), Channel(raw), Str(raw, "event"), Time(raw, "occurred_at"), Long(raw, "seq") ?? 0, new PositionData(new PositionChange(Str(position, "symbol") ?? string.Empty, Str(position, "asset_class"), Str(position, "side") ?? string.Empty, Str(position, "quantity") ?? "0", position.TryGetProperty("closed", out var closed) && closed.ValueKind == JsonValueKind.True, Str(position, "average_entry_price"))));
            case "snapshot":
                var channel = Channel(raw);

                return new SnapshotMessage(endpoint, raw, Strings(raw, "subscriptions"), Context(raw), channel, Str(raw, "event"), Time(raw, "occurred_at"), Long(raw, "seq") ?? 0, Time(raw, "as_of"), new SnapshotReason(Str(raw, "reason") ?? string.Empty), (int)(Long(raw, "part") ?? 1), (int)(Long(raw, "parts") ?? 1), new SnapshotData(Items<Order>(raw, channel, "orders"), Items<Position>(raw, channel, "positions")));
            case "status":
                var status = Data(raw, "status");

                return new StatusMessage(endpoint, raw, Strings(raw, "subscriptions"), Context(raw, "source", "account_id"), Channel(raw), Str(raw, "event"), Time(raw, "occurred_at"), new StatusData(new StreamStatus(new StreamState(Str(status, "state") ?? string.Empty), Why(Str(status, "reason")), Time(status, "since"))));
            case "access.changed":
                var access = Data(raw, "access");
                var removed = Array(access, "removed").Select(account => new StreamAccessRemoved(Str(account, "connection_account_id") ?? string.Empty, new TradingMode(Str(account, "mode") ?? string.Empty), Str(account, "reason") ?? string.Empty)).ToList();

                return new AccessChangedMessage(endpoint, raw, Strings(raw, "subscriptions"), OptionalContext(raw), OptionalChannel(raw), Str(raw, "event"), Time(raw, "occurred_at"), new AccessData(new StreamAccess(Accounts(access, "added"), removed, Long(access, "grant_version") ?? 0)));
            case "error":
                return new StreamErrorMessage(endpoint, raw, Str(raw, "id"), Str(raw, "code") ?? string.Empty, Str(raw, "message") ?? string.Empty);
            case "goodbye":
                return new GoodbyeMessage(endpoint, raw, new GoodbyeReason(Str(raw, "reason") ?? string.Empty), Long(raw, "reconnect_after_ms") is { } after ? TimeSpan.FromMilliseconds(Math.Min(after, int.MaxValue)) : null);
            default:
                return AppEvent(endpoint, raw);
        }
    }

    // Known by its shape, not by a list of types: a new kind of app event is read with no change here.
    private static AppEventMessage? AppEvent(StreamEndpoint endpoint, JsonElement raw)
    {
        if (Str(raw, "event_id") is not { } eventId || Str(raw, "channel") is not { } channel || Str(raw, "event") is not { } name || !raw.TryGetProperty("context", out var context) || Str(context, "account_id") == null || !raw.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new AppEventMessage(endpoint, raw, Strings(raw, "subscriptions"), ReadContext(context), new StreamChannel(channel), name, Time(raw, "occurred_at"), eventId, EventData(data));
    }

    private static AppEventData EventData(JsonElement data) => new AppEventData(
        Member(data, "signal", JsonValueKind.Object) is { } signal ? new StreamSignal(Str(signal, "id") ?? string.Empty, Str(signal, "webhook_id") ?? string.Empty) : null,
        Member(data, "trade", JsonValueKind.Object) is { } trade ? new StreamTrade(Str(trade, "id") ?? string.Empty, Str(trade, "subscription_id") ?? string.Empty, Str(trade, "strategy_id") ?? string.Empty, Str(trade, "status") ?? string.Empty) : null,
        Member(data, "analytics", JsonValueKind.Object) is { } analytics ? new StreamAnalytics(Str(analytics, "id") ?? string.Empty) : null,
        data);

    /// <summary>The object <paramref name="name"/> of the message's <c>data</c>. A message without it is malformed.</summary>
    private static JsonElement Data(JsonElement message, string name) =>
        Member(message, "data", JsonValueKind.Object) is { } data && Member(data, name, JsonValueKind.Object) is { } value ? value : throw new FormatException("The data of the message has no " + name + ".");

    /// <summary>The list of a snapshot when its channel names it, else an empty one. A list that is missing is malformed, not empty: the reader replaces what it holds with it.</summary>
    private static IReadOnlyList<T> Items<T>(JsonElement message, StreamChannel channel, string name)
    {
        if (channel.Value != name)
        {
            return new List<T>();
        }

        if (Member(message, "data", JsonValueKind.Object) is not { } data || Member(data, name, JsonValueKind.Array) is not { } items)
        {
            throw new FormatException("The data of the message has no " + name + ".");
        }

        return items.EnumerateArray().Select(Model<T>).ToList();
    }

    private static OrderData Update(JsonElement message)
    {
        var order = Data(message, "order");
        var fill = Member(message.GetProperty("data"), "fill", JsonValueKind.Object) is { } execution
            ? new StreamFill(Str(execution, "execution_id"), Str(execution, "quantity") ?? string.Empty, Str(execution, "price") ?? string.Empty)
            : null;

        return new OrderData(Model<Order>(order), fill);
    }

    private static StreamFailureReason? Why(string? reason)
    {
        if (reason == null)
        {
            return null;
        }

        return new StreamFailureReason(reason);
    }

    private static T Model<T>(JsonElement element)
    {
        return Newtonsoft.Json.JsonConvert.DeserializeObject<T>(element.GetRawText(), Transport.Settings) ?? throw new JsonException("The message has no " + typeof(T).Name + ".");
    }

    // The constructors refuse what is missing.
    private static StreamBar Bar(JsonElement bar) => new StreamBar(Str(bar, "symbol")!, new BarTimeframe(Str(bar, "timeframe")!), new BarList.SessionEnum(Str(bar, "session")!), Time(bar, "time") ?? throw new FormatException("The bar has no time."), Str(bar, "open")!, Str(bar, "high")!, Str(bar, "low")!, Str(bar, "close")!, Str(bar, "volume"), bar.GetProperty("closed").GetBoolean());

    internal static JsonElement? Member(JsonElement element, string name, JsonValueKind kind) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == kind ? value : null;

    internal static string? Str(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long? Long(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : null;

    internal static DateTimeOffset? Time(JsonElement element, string name) => Str(element, name) is { } text && DateTimeOffset.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var moment) ? moment : null;

    private static IEnumerable<JsonElement> Array(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToList() : new List<JsonElement>();

    internal static IReadOnlyList<string> Strings(JsonElement element, string name) => Array(element, name).Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString() ?? string.Empty).ToList();

    private static StreamChannel Channel(JsonElement message) => new StreamChannel(Str(message, "channel") ?? string.Empty);

    internal static StreamChannel? OptionalChannel(JsonElement message) => Str(message, "channel") is { } channel ? new StreamChannel(channel) : (StreamChannel?)null;

    internal static StreamContext? OptionalContext(JsonElement message) => Member(message, "context", JsonValueKind.Object) is { } context ? ReadContext(context) : null;

    private static IReadOnlyList<StreamChannel> Channels(JsonElement element, string name) => Strings(element, name).Select(channel => new StreamChannel(channel)).ToList();

    /// <summary>
    /// Whose the message is: a broker account, or what one of <paramref name="others"/> names (<c>source</c>, <c>account_id</c>). A message without it is malformed: it is not
    /// delivered with empty values (the parser turns the exception into an <see cref="UnknownMessage"/> that says why).
    /// </summary>
    private static StreamContext Context(JsonElement message, params string[] others)
    {
        message.TryGetProperty("context", out var context);

        if (!IsAccount(context) && others.All(other => string.IsNullOrEmpty(Str(context, other))))
        {
            throw new FormatException("The context of the message has no valid account: connection_account_id, mode and broker_slug are required" + string.Concat(others.Select(other => ", or " + other)) + ".");
        }

        return ReadContext(context);
    }

    private static StreamContext ReadContext(JsonElement context) => new StreamContext(Str(context, "connection_account_id"), Str(context, "mode") is { } mode ? new TradingMode(mode) : (TradingMode?)null, Str(context, "broker_slug"), Str(context, "platform_broker_slug"), Str(context, "source"), Str(context, "account_id"));

    private static StreamAccountKey Key(JsonElement account)
    {
        var broker = Str(account, "broker_slug")!;

        return new StreamAccountKey(Str(account, "connection_account_id")!, new TradingMode(Str(account, "mode")!), broker, Str(account, "platform_broker_slug") ?? broker);
    }

    /// <summary>The accounts of a list (<c>hello.accounts</c>, <c>access.changed.added</c>); an entry that is not a valid account is left out, so one bad entry does not hide the rest (and the hello that makes the stream subscribe).</summary>
    private static IReadOnlyList<StreamAccountInfo> Accounts(JsonElement element, string name) => Array(element, name).Where(IsAccount).Select(account => new StreamAccountInfo(Key(account), Channels(account, "channels"))).ToList();

    private static bool IsAccount(JsonElement element) => !string.IsNullOrEmpty(Str(element, "connection_account_id")) && !string.IsNullOrEmpty(Str(element, "mode")) && !string.IsNullOrEmpty(Str(element, "broker_slug"));

    private static SubscribedTarget Target(JsonElement target) => new SubscribedTarget(IsAccount(target) ? Key(target) : null, Str(target, "source"), Str(target, "state") == "active", Why(Str(target, "reason")));

    private static IReadOnlyList<RejectedSymbol> Rejected(JsonElement element) => Array(element, "rejected_symbols").Select(rejected => new RejectedSymbol(Str(rejected, "symbol") ?? string.Empty, Str(rejected, "code") ?? string.Empty)).ToList();
}
