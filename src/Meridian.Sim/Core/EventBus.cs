namespace Meridian.Sim.Core;

/// <summary>Marker for simulation events. Events are transient: they are flushed within the tick that raised them.</summary>
public interface ISimEvent { }

/// <summary>
/// Queued publish/subscribe bus. Published events are queued and dispatched in FIFO order when the
/// simulation calls <see cref="Flush"/>; handlers run in subscription order. Handlers may publish further
/// events, which are dispatched in the same flush. Because subscriptions are made by code (not state),
/// the bus itself is never saved; the queue is always empty between ticks.
/// </summary>
public sealed class EventBus
{
    private readonly Dictionary<Type, List<Action<ISimEvent>>> _handlers = new();
    private readonly Queue<ISimEvent> _queue = new();
    private readonly List<Action<ISimEvent>> _allHandlers = new();

    /// <summary>Safety valve against handler loops that publish forever.</summary>
    public int MaxEventsPerFlush { get; set; } = 1_000_000;

    public long TotalDispatched { get; private set; }
    public int Pending => _queue.Count;

    public void Subscribe<T>(Action<T> handler) where T : ISimEvent
    {
        if (!_handlers.TryGetValue(typeof(T), out var list)) _handlers[typeof(T)] = list = new();
        list.Add(e => handler((T)e));
    }

    /// <summary>Receives every event (used by logging and the headless report).</summary>
    public void SubscribeAll(Action<ISimEvent> handler) => _allHandlers.Add(handler);

    public void Publish(ISimEvent evt) => _queue.Enqueue(evt ?? throw new ArgumentNullException(nameof(evt)));

    public void Flush()
    {
        int processed = 0;
        while (_queue.Count > 0)
        {
            if (++processed > MaxEventsPerFlush)
                throw new InvalidOperationException($"EventBus flush exceeded {MaxEventsPerFlush} events; a handler is probably re-publishing in a loop.");
            var evt = _queue.Dequeue();
            if (_handlers.TryGetValue(evt.GetType(), out var list))
                foreach (var h in list) h(evt);
            foreach (var h in _allHandlers) h(evt);
            TotalDispatched++;
        }
    }
}

// Built-in clock events.
public sealed record DayStartedEvent(GameDate Date) : ISimEvent;
public sealed record MonthStartedEvent(GameDate Date) : ISimEvent;
public sealed record YearStartedEvent(GameDate Date) : ISimEvent;
public sealed record CommandRejectedEvent(long Sequence, string CommandType, string Reason) : ISimEvent;
