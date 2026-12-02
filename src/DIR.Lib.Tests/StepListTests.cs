using System;
using System.Collections.Generic;
using System.Linq;
using DIR.Lib;
using DIR.Lib.Layout;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// <see cref="Builder.StepMark"/> and <see cref="Builder.StepList"/>: each phase's mark and ink (the pending ring is the spinner's
/// ring, a running step is the busy button's spinner), the names standing still whatever the phases, the numbers, and the running
/// step's name in body text.
/// </summary>
public class StepListTests
{
    private static RGBAColor32 Hex(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0xff);

    private static readonly UiPalette Palette = new()
    {
        ContentBg = Hex(0x101318), PanelBg = Hex(0x171b22), HeaderBg = Hex(0x1e232c), Separator = Hex(0x2a3039),
        SeparatorStrong = Hex(0x3c444f), BodyText = Hex(0xe2e6ec), DimText = Hex(0x8b939f), Accent = Hex(0xff5e00),
        Selection = Hex(0x302820), Info = Hex(0x5aa0ff), Warn = Hex(0xe6b800), Error = Hex(0xff7a70), Success = Hex(0x3ddc97), Focus = Hex(0xff5e00),
    };

    private static readonly UiTheme Theme = new() { Palette = Palette, Metrics = new UiMetrics(14f, 6f, 28f, 24f, 28f) { ControlRadius = 8f } };

    private sealed class FloatCtx : IMeasureContext<float>
    {
        public Size<float> MeasureText(ReadOnlySpan<char> text, float fontSize) => new(text.Length * 8f, 14f);
        public float ToSurface(float designUnits) => designUnits;
        public float ToSurfaceX(float designUnits) => designUnits;
        public float ToSurfaceY(float designUnits) => designUnits;
    }

    private static List<ArrangedNode<float>> Arrange(Node node)
        => [.. Engine.Arrange(Builder.VStack(Builder.HStack(node).WStar()).Stretch(), new Rect<float>(0, 0, 400f, 200f), new FloatCtx())];

    private static IEnumerable<Content.Icon> Icons(List<ArrangedNode<float>> a)
        => a.Select(n => n.Node).OfType<Node.Leaf>().Select(l => l.Content).OfType<Content.Icon>();

    private static bool HasRing(List<ArrangedNode<float>> a) => a.Any(n => n.Node.BorderStyle?.Color == Palette.SeparatorStrong);

    private static List<ArrangedNode<float>> Texts(List<ArrangedNode<float>> a)
        => [.. a.Where(n => n.Node is Node.Leaf { Content: Content.Text })];

    private static Content.Text TextOf(ArrangedNode<float> n) => (Content.Text)((Node.Leaf)n.Node).Content;

    [Theory]
    [InlineData(StepPhase.Running, IconKind.Spinner, "Accent", true)]
    [InlineData(StepPhase.Stopping, IconKind.Spinner, "DimText", true)]
    [InlineData(StepPhase.Done, IconKind.Check, "Success", false)]
    [InlineData(StepPhase.Failed, IconKind.Warning, "Error", false)]
    [InlineData(StepPhase.Skipped, IconKind.Minus, "DimText", false)]
    public void Each_phase_draws_its_mark_in_its_ink(StepPhase phase, IconKind kind, string ink, bool ring)
    {
        var mark = Builder.StepMark(phase, Theme, 16f);
        var arranged = Arrange(mark);
        var icon = Icons(arranged).ShouldHaveSingleItem();
        icon.Kind.ShouldBe(kind);
        icon.Color.ShouldBe(ink switch
        {
            "Accent" => Palette.Accent,
            "Success" => Palette.Success,
            "Error" => Palette.Error,
            _ => Palette.DimText,
        });
        HasRing(arranged).ShouldBe(ring, "only a spinner turns on a ring");
        var box = arranged.Single(n => ReferenceEquals(n.Node, mark)).Bounds;
        box.Width.ShouldBe(16f, "the mark is as wide as asked");
        box.Height.ShouldBe(16f);

        // A spinner fills its box, as its ring does; a glyph inks three quarters of it, centred, so it weighs what the ring does.
        var inked = arranged.Single(n => n.Node is Node.Leaf { Content: Content.Icon }).Bounds;
        var side = ring ? 16f : 12f;
        inked.Width.ShouldBe(side);
        inked.Height.ShouldBe(side);
        (inked.X + (inked.Width / 2f)).ShouldBe(box.X + 8f, 0.01f, "centred across the box");
        (inked.Y + (inked.Height / 2f)).ShouldBe(box.Y + 8f, 0.01f, "and down it");
    }

    [Fact]
    public void A_pending_step_waits_on_the_spinners_empty_ring_and_none_draws_nothing()
    {
        var pending = Arrange(Builder.StepMark(StepPhase.Pending, Theme, 16f));
        Icons(pending).ShouldBeEmpty("no arc: nothing turns yet");
        HasRing(pending).ShouldBeTrue("the ring its spinner will turn on");
        var ringOf = pending.Single(n => n.Node.BorderStyle?.Color == Palette.SeparatorStrong);
        var spinnerRing = Arrange(Builder.Spinner(Theme, 16f)).Single(n => n.Node.BorderStyle?.Color == Palette.SeparatorStrong);
        ringOf.Node.BorderStyle.ShouldBe(spinnerRing.Node.BorderStyle, "the same ring, stroke and radius");

        var noMark = Builder.StepMark(StepPhase.None, Theme, 16f);
        var none = Arrange(noMark);
        Icons(none).ShouldBeEmpty();
        HasRing(none).ShouldBeFalse();
        none.Single(n => ReferenceEquals(n.Node, noMark)).Bounds.Width.ShouldBe(16f, "its room is kept");
    }

    [Fact]
    public void The_names_stand_still_whatever_the_phases()
    {
        StepListItem[] rest = [new("deblur", StepPhase.None), new("denoise", StepPhase.None), new("recombine", StepPhase.None)];
        StepListItem[] run = [new("deblur", StepPhase.Done), new("denoise", StepPhase.Running), new("recombine", StepPhase.Pending)];
        StepListItem[] ended = [new("deblur", StepPhase.Done), new("denoise", StepPhase.Failed), new("recombine", StepPhase.Skipped)];

        var atRest = Texts(Arrange(Builder.StepList(rest, Theme, 15f))).Select(n => n.Bounds).ToList();
        Texts(Arrange(Builder.StepList(run, Theme, 15f))).Select(n => n.Bounds).ShouldBe(atRest);
        Texts(Arrange(Builder.StepList(ended, Theme, 15f))).Select(n => n.Bounds).ShouldBe(atRest);
    }

    [Fact]
    public void Rows_read_their_numbers_and_the_step_under_way_is_body_text()
    {
        StepListItem[] run = [new("deblur", StepPhase.Done), new("denoise", StepPhase.Running), new("recombine", StepPhase.Pending)];
        var texts = Texts(Arrange(Builder.StepList(run, Theme, 15f))).Select(TextOf).ToList();
        texts.Select(t => t.Value).ShouldBe(["1. deblur", "2. denoise", "3. recombine"]);
        texts.Select(t => t.Color).ShouldBe([Palette.DimText, Palette.BodyText, Palette.DimText]);

        StepListItem[] stopping = [new("deblur", StepPhase.Stopping)];
        TextOf(Texts(Arrange(Builder.StepList(stopping, Theme, 15f))).Single()).Color.ShouldBe(Palette.BodyText, "still under way");

        TextOf(Texts(Arrange(Builder.StepList(stopping, Theme, 15f, numbered: false))).Single()).Value.ShouldBe("deblur");
    }

    [Fact]
    public void The_rows_are_one_under_the_other_with_no_gap()
    {
        StepListItem[] steps = [new("a", StepPhase.None), new("b", StepPhase.None)];
        var rows = Texts(Arrange(Builder.StepList(steps, Theme, 15f)));
        rows.Count.ShouldBe(2);
        // Row height is the mark's size (15); the 14 high text sits centred in it (tops 0.5 and 15.5), so any gap moves the second.
        rows[0].Bounds.Y.ShouldBe(0.5f, 0.001f);
        rows[1].Bounds.Y.ShouldBe(15.5f, 0.001f);
        rows[1].Bounds.X.ShouldBe(rows[0].Bounds.X);
    }

    [Fact]
    public void A_step_name_cut_to_the_row_carries_its_whole_numbered_label_on_hover()
    {
        StepListItem[] steps = [new("remove-stars", StepPhase.None), new("denoise", StepPhase.Running)];
        var texts = Texts(Arrange(Builder.StepList(steps, Theme, 15f)));
        texts.Select(n => n.Node.Tooltip).ShouldBe(["1. remove-stars", "2. denoise"]);
        texts.Select(n => n.Node.Tooltip).ShouldBe(texts.Select(n => TextOf(n).Value));
    }
}
