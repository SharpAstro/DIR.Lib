using System.Runtime.CompilerServices;
using DIR.Lib.Layout;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// What the engine works out about a node is kept on that node. So nothing process-wide holds a tree: a finished one goes with its
/// host, and with it what its handlers capture and the renderer it was measured with. The tables it was kept in before were weak
/// ones, whose GC handles a tree built per frame churned (SharpAstro/DIR.Lib#341), and then strong ones, which kept 75 finished
/// pictures (389 MB) of a program that draws one window after another.
/// </summary>
public class LayoutNodeFactsTests
{
    private static readonly Size<float> Room = new(200f, 100f);

    private sealed class Held
    {
        public int Pressed;
    }

    /// <summary>Measures a character as one unit of either kind, under a key of its own, and counts how often it is asked.</summary>
    private sealed class PixelCtx : IMeasureContext<float>
    {
        public int Asked { get; private set; }

        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize)
        {
            Asked++;
            return new Size<float>(text.Length * fontSize, fontSize);
        }

        public float ToSurface(float designUnits) => designUnits;

        public object? MeasureKey => "pixels";
    }

    private sealed class CellCtx : IMeasureContext<int>
    {
        public int Asked { get; private set; }

        public Size<int> MeasureText(ReadOnlySpan<char> text, float fontSize)
        {
            Asked++;
            return new Size<int>(text.Length, 1);
        }

        public int ToSurface(float designUnits) => (int)designUnits;

        public object? MeasureKey => "cells";
    }

    private static Node Rows(string first) => Builder.VStack(Builder.Text(first, 13f), Builder.Text("two", 13f)).WStar().HAuto().Pad(4f);

    [Fact]
    public void AFinishedTreeGoesWithWhatItsHandlersCaptureAndTheRendererItWasMeasuredWith()
    {
        var (tree, captured, renderer) = DrawnOnce();

        Collect();

        tree.IsAlive.ShouldBeFalse("the tree");
        captured.IsAlive.ShouldBeFalse("what a press handler captures");
        renderer.IsAlive.ShouldBeFalse("the renderer, with its picture");
    }

    [Fact]
    public void ANodeAHostKeepsDoesNotKeepTheRendererItWasMeasuredWith()
    {
        var kept = Rows("kept");
        var renderer = MeasuredOnce(kept);

        Collect();

        renderer.IsAlive.ShouldBeFalse();
        NodeFacts.KnownOf(kept).ShouldNotBeNull("the node itself still knows its measures").Measures.ShouldNotBeNull();
    }

    [Fact]
    public void WhatTheEngineKnowsOfANodeIsNoPartOfItsValue()
    {
        var measured = Builder.Text("a row", 13f).RowH(20f);
        var twin = Builder.Text("a row", 13f).RowH(20f);
        var printed = measured.ToString();

        Engine.Measure(measured, Room, new PixelCtx());

        NodeFacts.KnownOf(measured).ShouldNotBeNull();
        NodeFacts.KnownOf(twin).ShouldBeNull();
        measured.Equals(twin).ShouldBeTrue();
        measured.GetHashCode().ShouldBe(twin.GetHashCode());
        measured.ToString().ShouldBe(printed);
    }

    [Fact]
    public void ACopyMadeWithWithStartsWithNoFactsAndLeavesItsSourceItsOwn()
    {
        // The copy constructor copies every field, the facts too: a copy that took them for its own would answer with the size its
        // source has.
        var ctx = new PixelCtx();
        var source = new Node.Leaf(new Content.Text("ab", 10f));
        Engine.Measure(source, Room, ctx).Width.ShouldBe(20f);
        var facts = NodeFacts.KnownOf(source);

        var copy = source with { Content = new Content.Text("abcd", 10f) };
        NodeFacts.KnownOf(copy).ShouldBeNull();
        Engine.Measure(copy, Room, ctx).Width.ShouldBe(40f);

        NodeFacts.KnownOf(source).ShouldBeSameAs(facts);
        Engine.Measure(source, Room, ctx).Width.ShouldBe(20f);
        ctx.Asked.ShouldBe(2, "each was measured once");
    }

    [Fact]
    public void ACopyHoldsItsSourceOnlyUntilItIsMeasuredItself()
    {
        var (source, copy) = CopyOfAMeasuredNode();
        Engine.Measure(copy, Room, new PixelCtx());

        Collect();

        source.IsAlive.ShouldBeFalse();
        GC.KeepAlive(copy);
    }

    [Fact]
    public void ATreeDrawnInPixelsAndInCellsKeepsTheMeasuresOfBoth()
    {
        var tree = Rows("one");
        var pixels = new PixelCtx();
        var cells = new CellCtx();
        var inPixels = Engine.Measure(tree, Room, pixels);
        var inCells = Engine.Measure(tree, new Size<int>(80, 25), cells);

        for (var again = 0; again < 2; again++)
        {
            Engine.Measure(tree, Room, pixels).ShouldBe(inPixels);
            Engine.Measure(tree, new Size<int>(80, 25), cells).ShouldBe(inCells);
        }

        pixels.Asked.ShouldBe(2, "two texts, each measured once in pixels");
        cells.Asked.ShouldBe(2, "and once in cells");
    }

    [Fact]
    public async Task TwoThreadsThatMeetANewNodeAtOnceGoOnWithTheSameFacts()
    {
        var nodes = Enumerable.Range(0, 20_000).Select(i => Builder.Text($"row {i}", 13f)).ToArray();
        using var bothReady = new Barrier(2);
        NodeFacts[] Ask()
        {
            var facts = new NodeFacts[nodes.Length];
            bothReady.SignalAndWait(TestContext.Current.CancellationToken);
            for (var i = 0; i < nodes.Length; i++)
            {
                facts[i] = NodeFacts.Of(nodes[i]);
            }

            return facts;
        }

        var one = Task.Factory.StartNew(Ask, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var other = Task.Factory.StartNew(Ask, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var (first, second) = (await one, await other);

        for (var i = 0; i < nodes.Length; i++)
        {
            if (!ReferenceEquals(first[i], second[i]) || !ReferenceEquals(first[i].Owner, nodes[i]))
            {
                Assert.Fail($"node {i} has two sets of facts, or another node's");
            }
        }
    }

    // Not inlined, so that none of its locals outlives the call. The same goes for the next two.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Tree, WeakReference Captured, WeakReference Renderer) DrawnOnce()
    {
        var held = new Held();
        var tree = Builder.VStack(
            Builder.Text("a row", 13f).RowH(20f).Clickable(new HitResult.ButtonHit("row"), _ => held.Pressed++),
            Builder.Box(4f, 4f, new RGBAColor32(1, 2, 3, 255))).WStar().HStar();
        return (new WeakReference(tree), new WeakReference(held), MeasuredOnce(tree));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference MeasuredOnce(Node tree)
    {
        var renderer = new RgbaImageRenderer(64, 48);
        var ctx = new PixelMeasureContext<RgbaImage>(renderer, Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf"));
        Engine.Measure(tree, new Size<float>(64f, 48f), ctx);
        Engine.Arrange(tree, new Rect<float>(0f, 0f, 64f, 48f), ctx).Length.ShouldBeGreaterThan(1);
        return new WeakReference(renderer);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Source, Node Copy) CopyOfAMeasuredNode()
    {
        var source = Rows("source");
        Engine.Measure(source, Room, new PixelCtx());
        return (new WeakReference(source), source.Pad(6f));
    }

    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}
