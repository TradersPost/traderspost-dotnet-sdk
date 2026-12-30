#nullable enable

using System;
using System.Runtime.Serialization;
using TradersPost.Model;

namespace TradersPost.Streaming;

/// <summary>
/// A bar of the stream: the <see cref="Bar"/> that <c>client.Bars.ListAsync</c> returns, with the series it belongs to and whether it is over, so the
/// code that draws the history draws the live bars too.
/// </summary>
[System.Text.Json.Serialization.JsonConverter(typeof(TradersPost.Client.ModelJsonConverter))]
[DataContract(Name = "StreamBar")]
public sealed class StreamBar : Bar
{
    [Newtonsoft.Json.JsonConstructor]
    private StreamBar()
    {
    }

    /// <summary>A bar of the stream.</summary>
    public StreamBar(string symbol, BarTimeframe timeframe, BarList.SessionEnum session, DateTimeOffset time, string open, string high, string low, string close, string? volume, bool closed)
        : base(time, open, high, low, close, volume)
    {
        this.Symbol = symbol ?? throw new ArgumentNullException(nameof(symbol));
        this.Timeframe = timeframe;
        this.Session = session;
        this.Closed = closed;
    }

    /// <summary>The symbol as TradersPost reads it.</summary>
    [DataMember(Name = "symbol", EmitDefaultValue = true)]
    public string Symbol { get; set; } = string.Empty;

    /// <summary>How long the bar is.</summary>
    [DataMember(Name = "timeframe", EmitDefaultValue = true)]
    public BarTimeframe Timeframe { get; set; }

    /// <summary>The hours the series covers: <c>regular</c> or <c>extended</c> for stocks, <c>continuous</c> for every other market.</summary>
    [DataMember(Name = "session", EmitDefaultValue = true)]
    public BarList.SessionEnum Session { get; set; }

    /// <summary>False while the bar is forming.</summary>
    [DataMember(Name = "closed", EmitDefaultValue = true)]
    public bool Closed { get; set; }
}
