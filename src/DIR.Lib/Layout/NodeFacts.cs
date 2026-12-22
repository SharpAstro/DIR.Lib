using System;
using System.Threading;

namespace DIR.Lib.Layout;

/// <summary>
/// What the layout engine has worked out about one node, kept on that node: whether its measure may be kept across calls
/// (<see cref="MeasurePurity"/>), what it holds (<see cref="ExtentFacts"/>) and its last measures (<see cref="MeasureMemo{T}"/>).
/// </summary>
/// <remarks>
/// <para>
/// On the node, so the facts live exactly as long as it does and nothing process-wide names a node. They were kept in tables beside
/// the nodes twice, and each table cost its hosts more than a lookup:
/// </para>
/// <list type="bullet">
/// <item>Weak tables: each entry is a dependent GC handle, so a tree built anew every frame churned one for every node of every
/// frame, and pilot-gui's Ideas page spent more than half its CPU in their finalizers and the collections behind them
/// (SharpAstro/DIR.Lib#341).</item>
/// <item>Two generations of strong references: a finished tree was held for up to twenty seconds, or until its host drew again, and
/// with it whatever its handlers capture and the renderer that measured it, picture and all. A test program that draws one
/// window after another held 75 finished pictures that way, 389 MB of them.</item>
/// </list>
/// <para>
/// A node is an immutable record, so two things hold for the one field that changes (<see cref="NodeFactsSlot"/>). It is no part of
/// the node's value: a measured node equals its unmeasured twin. And a copy made with <c>with</c> starts with no facts: the copy
/// constructor copies every field, this one too, so the facts name the node they are about (<see cref="Owner"/>), and a node that
/// finds another's in its slot has none of its own yet. (Until then the copy holds its source, one node back and never a chain of
/// them.)
/// </para>
/// <para>
/// Any thread may ask. The slot is filled by an exchange that only one thread wins, so two that meet a new node at once go on with
/// the same object, and what either writes into it is the same answer.
/// </para>
/// </remarks>
internal sealed class NodeFacts(Node owner)
{
    /// <summary>The node these facts are about.</summary>
    public Node Owner { get; } = owner;

    /// <summary>Whether the node's measure reads nothing that changes behind its back, once that has been asked.</summary>
    public MeasurePurity.Answer Purity;

    /// <summary>What the node holds, once that has been asked, unless it follows a text editor's state.</summary>
    public ExtentFacts? Extents;

    /// <summary>The node's last measures, the first of one per coordinate type it was measured in.</summary>
    public KeptMeasures? Measures;

    /// <summary>The facts of <paramref name="node"/>, or null when nothing has been asked about it yet.</summary>
    public static NodeFacts? KnownOf(Node node)
        => node.Facts.Value is { } facts && ReferenceEquals(facts.Owner, node) ? facts : null;

    /// <summary>The facts of <paramref name="node"/>, with nothing in them yet when it is new.</summary>
    public static NodeFacts Of(Node node)
    {
        var seen = node.Facts.Value;
        if (seen is not null && ReferenceEquals(seen.Owner, node))
        {
            return seen;
        }

        var made = new NodeFacts(node);
        var before = Interlocked.CompareExchange(ref node.Facts.Value, made, seen);

        // Not what was seen: another thread was first, and only a node's own facts are ever put in its slot.
        return before is null || ReferenceEquals(before, seen) ? made : before;
    }
}

/// <summary>
/// Where a <see cref="Node"/> keeps its <see cref="NodeFacts"/>. It equals every other of its kind, so a record's equality and its hash
/// pass it by.
/// </summary>
internal struct NodeFactsSlot : IEquatable<NodeFactsSlot>
{
    public NodeFacts? Value;

    public readonly bool Equals(NodeFactsSlot other) => true;

    public override readonly bool Equals(object? obj) => obj is NodeFactsSlot;

    public override readonly int GetHashCode() => 0;
}

public abstract partial record Node
{
    /// <summary>What the engine has worked out about this node: the one field that changes, and no part of the node's value
    /// (<see cref="NodeFacts"/>).</summary>
    internal NodeFactsSlot Facts;
}
