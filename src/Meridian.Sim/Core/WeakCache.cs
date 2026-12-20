using System.Runtime.CompilerServices;

namespace Meridian.Sim.Core;

/// <summary>
/// A per-object cache of derived data (rules parsed from content, geometry built from a map): a <see cref="ConditionalWeakTable{TKey,TValue}"/>
/// behind a lock, with a lock-free fast path for the key used last. Rules lookups run millions of times a campaign with the same content.
/// </summary>
public sealed class WeakCache<TKey, TValue> where TKey : class where TValue : class
{
    private sealed class Entry(TKey key, TValue value)
    {
        public readonly TKey Key = key;
        public readonly TValue Value = value;
    }

    private readonly ConditionalWeakTable<TKey, TValue> _table = new();
    private Entry? _last;

    public TValue Get(TKey key, ConditionalWeakTable<TKey, TValue>.CreateValueCallback build)
    {
        var last = Volatile.Read(ref _last);
        if (last is not null && ReferenceEquals(last.Key, key)) return last.Value;
        TValue value;
        lock (_table) value = _table.GetValue(key, build);
        Volatile.Write(ref _last, new Entry(key, value));
        return value;
    }
}
