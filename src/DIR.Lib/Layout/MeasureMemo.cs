using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading;

namespace DIR.Lib.Layout;

/// <summary>
/// What decides whether a subtree's measure may be kept across calls: it must read nothing that changes behind the
/// node's back. Nodes and their content are immutable records, so a measure is a pure function of the node, the
/// available size and the context, with two exceptions: a <see cref="Content.TextEditor"/> measures its
/// <c>State.Text</c> and a <see cref="Content.TextInput"/> its <c>State.Placeholder</c>, and both live in mutable
/// caller-owned state. A subtree holding either is never kept, because the same node would measure differently
/// after a keystroke.
/// </summary>
internal static class MeasurePurity
{
    /// <summary>What <see cref="NodeFacts.Purity"/> holds: a node nobody asked about yet is neither.</summary>
    internal enum Answer
    {
        NotAsked,
        Pure,
        ReadsMutable,
    }

    /// <summary>True when nothing under <paramref name="node"/> measures from mutable state. Computed once per node.</summary>
    public static bool IsPure(Node node)
    {
        var facts = NodeFacts.Of(node);
        if (facts.Purity == Answer.NotAsked)
        {
            facts.Purity = Compute(node) ? Answer.Pure : Answer.ReadsMutable;
        }

        return facts.Purity == Answer.Pure;
    }

    private static bool Compute(Node node)
    {
        // The narrow form can be the one measured, so it must be as pure as the node for the result to be kept.
        if (node.NarrowForm is { } narrowForm && !IsPure(narrowForm))
        {
            return false;
        }

        if (node.CellForm is { } cellForm && !IsPure(cellForm))
        {
            return false;
        }

        switch (node)
        {
            case Node.Leaf { Content: Content.TextEditor or Content.TextInput }:
                return false;
            case Node.Leaf:
                return true;
            case Node.Stack stack:
                return AllPure(stack.Children);
            case Node.Grid grid:
                return AllPure(grid.Cells);
            case Node.Wrap wrap:
                return AllPure(wrap.Children) && (wrap.FirstLineTrailing is not { } trailing || IsPure(trailing));
            case Node.Overlay overlay:
                return IsPure(overlay.Base) && IsPure(overlay.Top);
            case Node.Anchored anchored:
                return IsPure(anchored.Child);
            case Node.Dock dock:
                foreach (var docked in dock.Docked)
                {
                    if (!IsPure(docked.Child))
                    {
                        return false;
                    }
                }

                return IsPure(dock.Fill);
            case Node.Split split:
                return IsPure(split.First) && IsPure(split.Second);
            default:
                // A node kind this does not know may read anything: keep nothing of it.
                return false;
        }
    }

    private static bool AllPure(System.Collections.Immutable.ImmutableArray<Node> nodes)
    {
        foreach (var child in nodes)
        {
            if (!IsPure(child))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// The measure memo for one coordinate type. Two layers:
/// <list type="bullet">
/// <item>Within one public <see cref="Engine.Measure{T}"/> or <see cref="Engine.Arrange{T}"/> call, always: a
/// per-thread table keyed by node reference, available size and context reference, so no child is measured twice at
/// the same available size in one pass (the state cannot change during a pass).</item>
/// <item>Across calls, only when the context names a <see cref="IMeasureContext{T}.MeasureKey"/> and the subtree is
/// pure (<see cref="MeasurePurity"/>): a small ring of (available, key, result) slots, kept on the node itself and so for as long as
/// the node (<see cref="NodeFacts"/> says why not in a table).</item>
/// </list>
/// Nodes are keyed by REFERENCE, never by record equality, which would walk the whole subtree and equate two
/// distinct nodes that merely look alike.
/// </summary>
internal static class MeasureMemo<T> where T : INumber<T>
{
    private const int Slots = 4;

    private struct Slot
    {
        public Size<T> Available;
        public object Key;
        public Size<T> Result;
    }

    /// <summary>The ring of one node. Read and written under a lock on the entry itself: only this class can name one, and an object
    /// of its own to lock on would be one more for every node of every tree.</summary>
    private sealed class Entry : KeptMeasures
    {
        public readonly Slot[] Slots = new Slot[MeasureMemo<T>.Slots];
        public int Count;
        public int Next;
    }

    /// <summary>What is kept of <paramref name="node"/>'s measures in this coordinate type, or null.</summary>
    private static Entry? KeptOf(Node node) => FirstFrom(NodeFacts.KnownOf(node)?.Measures);

    private static Entry? FirstFrom(KeptMeasures? kept)
    {
        for (; kept is not null; kept = kept.Other)
        {
            if (kept is Entry entry)
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>The same, made when there is none yet. When two threads make one at once, the first on the node wins.</summary>
    private static Entry KeepOn(Node node)
    {
        var facts = NodeFacts.Of(node);
        Entry? made = null;
        while (true)
        {
            var first = facts.Measures;
            if (FirstFrom(first) is { } known)
            {
                return known;
            }

            made ??= new Entry();
            made.Other = first;
            if (ReferenceEquals(Interlocked.CompareExchange(ref facts.Measures, made, first), first))
            {
                return made;
            }
        }
    }

    private readonly struct CallKey(Node node, IMeasureContext<T> ctx, Size<T> available) : IEquatable<CallKey>
    {
        private readonly Node _node = node;
        private readonly IMeasureContext<T> _ctx = ctx;
        private readonly Size<T> _available = available;

        public bool Equals(CallKey other) =>
            ReferenceEquals(_node, other._node) && ReferenceEquals(_ctx, other._ctx)
            && _available.Width == other._available.Width && _available.Height == other._available.Height;

        public override bool Equals(object? obj) => obj is CallKey other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(RuntimeHelpers.GetHashCode(_node), RuntimeHelpers.GetHashCode(_ctx), _available.Width, _available.Height);
    }

    [ThreadStatic]
    private static Dictionary<CallKey, Size<T>>? _call;

    [ThreadStatic]
    private static int _depth;

    /// <summary>Opens (or joins) this thread's pass. Pair with <see cref="Exit"/> in a finally.</summary>
    public static void Enter() => _depth++;

    /// <summary>Leaves the pass; the outermost exit drops the per-call table, so nothing outlives the call.</summary>
    public static void Exit()
    {
        if (--_depth == 0)
        {
            if (_call is { } call)
            {
                // Clear keeps the grown capacity for the thread's life; drop a table one huge pass fattened.
                if (call.Count > CallTrimThreshold)
                {
                    _call = null;
                }
                else
                {
                    call.Clear();
                }
            }
        }
    }

    /// <summary>
    /// Entries in the per-call table past which the outermost <see cref="Exit"/> drops it instead of clearing it. A dictionary never
    /// shrinks on Clear, so without this one pass over a very large list would hold that capacity for the thread's life; a
    /// normal frame stays well under it and keeps its table.
    /// </summary>
    internal const int CallTrimThreshold = 4096;

    /// <summary>A test seam: whether this thread holds a per-call table (the outermost exit drops a fattened one). Not public API.</summary>
    internal static bool HasCallTable => _call is not null;

    /// <summary>A test seam: how many times this thread has asked the memo for a measure. Not public API.</summary>
    [ThreadStatic]
    internal static int Lookups;

    public static bool TryGet(Node node, Size<T> available, IMeasureContext<T> ctx, out Size<T> size, out object? key)
    {
        Lookups++;
        key = ctx.MeasureKey;
        if (_call is { } call && call.TryGetValue(new CallKey(node, ctx, available), out size))
        {
            return true;
        }

        if (key is not null && KeptOf(node) is { } entry)
        {
            lock (entry)
            {
                for (var i = 0; i < entry.Count; i++)
                {
                    ref var slot = ref entry.Slots[i];
                    if (slot.Available.Width == available.Width && slot.Available.Height == available.Height
                        && (ReferenceEquals(key, slot.Key) || key.Equals(slot.Key)))
                    {
                        size = slot.Result;
                        return true;
                    }
                }
            }
        }

        size = default;
        return false;
    }

    public static void Store(Node node, Size<T> available, IMeasureContext<T> ctx, object? key, Size<T> size)
    {
        (_call ??= [])[new CallKey(node, ctx, available)] = size;

        if (key is null || !MeasurePurity.IsPure(node))
        {
            return;
        }

        var entry = KeepOn(node);
        lock (entry)
        {
            // Replace the same (available, key) in place, else the oldest slot.
            var at = -1;
            for (var i = 0; i < entry.Count; i++)
            {
                ref var slot = ref entry.Slots[i];
                if (slot.Available.Width == available.Width && slot.Available.Height == available.Height
                    && (ReferenceEquals(key, slot.Key) || key.Equals(slot.Key)))
                {
                    at = i;
                    break;
                }
            }

            if (at < 0)
            {
                if (entry.Count < Slots)
                {
                    at = entry.Count++;
                }
                else
                {
                    at = entry.Next;
                    entry.Next = (entry.Next + 1) % Slots;
                }
            }

            entry.Slots[at] = new Slot { Available = available, Key = key, Result = size };
        }
    }
}

/// <summary>
/// What a node keeps of its measures in one coordinate type (<see cref="MeasureMemo{T}"/>). A tree drawn both in pixels and in cells
/// is measured in two, so a node holds a chain of them, one or two long.
/// </summary>
internal abstract class KeptMeasures
{
    /// <summary>What the same node keeps in another coordinate type, or null.</summary>
    public KeptMeasures? Other;
}
