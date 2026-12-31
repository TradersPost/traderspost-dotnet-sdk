#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace TradersPost.Streaming;

/// <summary>
/// The queue of <see cref="StreamBackpressure.DropOldest"/>: a full one makes room by dropping the oldest quote that waits, or the oldest forming bar with
/// a newer state of the same bar behind it, never anything else, and with neither waiting it holds the writer back. (A bounded channel of the framework can only drop whatever is oldest.)
/// </summary>
internal sealed class DropQuotesChannel : Channel<StreamMessage>
{
    private readonly object gate = new object();
    private readonly LinkedList<StreamMessage> waiting = new LinkedList<StreamMessage>();
    private readonly int capacity;
    private TaskCompletionSource changed = NewSignal();
    private bool completed;
    private Exception? failure;

    public DropQuotesChannel(int capacity)
    {
        this.capacity = capacity;
        this.Reader = new Read(this);
        this.Writer = new Write(this);
    }

    private static TaskCompletionSource NewSignal() => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    private void Signal()
    {
        var signal = this.changed;
        this.changed = NewSignal();
        signal.TrySetResult();
    }

    /// <summary>The oldest message that may be lost: something newer replaces it, in the queue or as the message about to join it.</summary>
    private LinkedListNode<StreamMessage>? Replaceable(StreamMessage? arriving = null)
    {
        var newer = new HashSet<object>();

        if (arriving is BarMessage next)
        {
            newer.Add(Identity(next));
        }

        LinkedListNode<StreamMessage>? oldest = null;

        for (var node = this.waiting.Last; node != null; node = node.Previous)
        {
            if (node.Value is QuoteMessage || node.Value is BarMessage bar && !newer.Add(Identity(bar)) && !bar.Data.Bar.Closed)
            {
                oldest = node;
            }
        }

        return oldest;
    }

    /// <summary>What names a bar: two messages with the same one are two states of it.</summary>
    private static object Identity(BarMessage bar) => (bar.Context.ConnectionAccountId, bar.Context.Mode, bar.Context.Source, bar.Data.Bar.Symbol, bar.Data.Bar.Timeframe, bar.Data.Bar.Session, bar.Data.Bar.Time, string.Join(' ', bar.Subscriptions));

    private sealed class Read : ChannelReader<StreamMessage>
    {
        private readonly DropQuotesChannel channel;

        public Read(DropQuotesChannel channel) => this.channel = channel;

        public override bool TryRead(out StreamMessage item)
        {
            lock (this.channel.gate)
            {
                if (this.channel.waiting.First is not { } first)
                {
                    item = null!;

                    return false;
                }

                item = first.Value;
                this.channel.waiting.RemoveFirst();
                this.channel.Signal();

                return true;
            }
        }

        public override async ValueTask<bool> WaitToReadAsync(CancellationToken cancellationToken = default)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Task signal;

                lock (this.channel.gate)
                {
                    if (this.channel.waiting.Count > 0)
                    {
                        return true;
                    }

                    if (this.channel.completed)
                    {
                        return this.channel.failure == null ? false : throw this.channel.failure;
                    }

                    signal = this.channel.changed.Task;
                }

                await signal.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private sealed class Write : ChannelWriter<StreamMessage>
    {
        private readonly DropQuotesChannel channel;

        public Write(DropQuotesChannel channel) => this.channel = channel;

        public override bool TryWrite(StreamMessage item)
        {
            lock (this.channel.gate)
            {
                if (this.channel.completed)
                {
                    return false;
                }

                if (this.channel.waiting.Count >= this.channel.capacity)
                {
                    if (this.channel.Replaceable(item) is not { } replaced)
                    {
                        return false;
                    }

                    this.channel.waiting.Remove(replaced);
                }

                this.channel.waiting.AddLast(item);
                this.channel.Signal();

                return true;
            }
        }

        public override async ValueTask<bool> WaitToWriteAsync(CancellationToken cancellationToken = default)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Task signal;

                lock (this.channel.gate)
                {
                    if (this.channel.completed)
                    {
                        return false;
                    }

                    if (this.channel.waiting.Count < this.channel.capacity || this.channel.Replaceable() != null)
                    {
                        return true;
                    }

                    signal = this.channel.changed.Task;
                }

                await signal.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        public override bool TryComplete(Exception? error = null)
        {
            lock (this.channel.gate)
            {
                if (this.channel.completed)
                {
                    return false;
                }

                this.channel.completed = true;
                this.channel.failure = error;
                this.channel.Signal();

                return true;
            }
        }
    }
}
