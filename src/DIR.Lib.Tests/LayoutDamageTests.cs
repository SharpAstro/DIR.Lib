using System;
using System.Collections.Generic;
using DIR.Lib;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests
{
    /// <summary>
    /// Damage between two painted frames: which rects a surface must repaint, so a mouse move stops
    /// costing a full-window repaint.
    /// </summary>
    /// <remarks>
    /// Pure geometry and equality, so all of it is pinnable offline -- which matters because the failure
    /// modes are invisible on screen in opposite directions. Too little damage leaves stale pixels that
    /// look like a rendering bug; too much silently gives back the whole saving while everything still
    /// LOOKS right, so nothing would ever fail.
    /// </remarks>
    public class LayoutDamageTests
    {
        private static readonly RGBAColor32 Plain = new(20, 20, 20, 255);
        private static readonly RGBAColor32 Lit = new(60, 60, 60, 255);

        [Fact]
        public void TheSignatureCarriesTheFocusRingAndChangingItIsDamage()
        {
            var plain = Layout.Builder.Box(80, 40).Bg(Plain);
            var ringed = plain.WithFocusRing(Lit, 2f);
            Layout.ArrangedNode<float>[] Frame(Layout.Node n) => [new Layout.ArrangedNode<float>(n, new Rect<float>(50, 50, 80, 40))];

            LayoutDamage.Signature(Frame(ringed)[0], null).FocusRing!.Width.ShouldBe(2f);
            LayoutDamage.Signature(Frame(plain)[0], null).FocusRing.ShouldBeNull();

            var damage = new List<Rect<float>>();
            LayoutDamage.Compute(Frame(plain), Frame(ringed), null, null, null, damage);
            damage.ShouldNotBeEmpty();
        }

        [Fact]
        public void ANodeThatBecomesDisabledDamagesWhatItHolds()
        {
            // The label is dimmed and declares nothing itself: the row it stands in, one node up, was disabled.
            static Layout.ArrangedNode<float> At(Layout.Node node, float y, int depth)
                => new(node, new Rect<float>(0, y, 100, 20)) { Depth = depth };
            Layout.Node Label() => Layout.Builder.Text("Gain", 14f, Lit);
            Layout.ArrangedNode<float>[] Frame(bool disabled)
            {
                var row = Layout.Builder.HStack(Label());
                return
                [
                    At(disabled ? row.Disabled("Not while a run is on") : row, 0, 0), At(Label(), 0, 1),
                    At(row, 40, 0), At(Label(), 40, 1),
                ];
            }

            var damage = new List<Rect<float>>();
            LayoutDamage.Compute(Frame(disabled: false), Frame(disabled: true), null, null, null, damage);
            damage.ShouldBe([new Rect<float>(0, 0, 100, 20)], "the row and its label share one rect here, and the row under them is as it was");

            damage.Clear();
            LayoutDamage.Compute(Frame(disabled: true), Frame(disabled: true), null, null, null, damage);
            damage.ShouldBeEmpty();
        }

        [Fact]
        public void ADisabledNodeOfANestedPaintDoesNotDisableTheOuterNodesAfterIt()
        {
            // As a painter captures it: a Fill leaf at depth 1 paints its own layout, whose disabled root (marked, depth 0)
            // is appended before the outer tree goes on at depth 1.
            static Layout.ArrangedNode<float> At(Layout.Node node, float y, int depth, bool marked = false)
                => new(node, new Rect<float>(0, y, 100, 20)) { Depth = depth, IsDisabled = marked };
            Layout.Node Label() => Layout.Builder.Text("Gain", 14f, Lit);
            Layout.ArrangedNode<float>[] Frame(bool outerDisabled) =>
            [
                At(Layout.Builder.VStack(), 0, 0),
                At(Layout.Builder.Fill(key: "pane"), 0, 1),
                At(Layout.Builder.HStack().Disabled("Not while a run is on"), 0, 0, marked: true),
                At(outerDisabled ? Label().Disabled("Not connected") : Label(), 40, 1, marked: outerDisabled),
            ];

            var damage = new List<Rect<float>>();
            LayoutDamage.Compute(Frame(outerDisabled: false), Frame(outerDisabled: true), null, null, null, damage);

            damage.ShouldBe([new Rect<float>(0, 40, 100, 20)], "the outer label was enabled until it got its own reason");
        }

        [Fact]
        public void ANodeAPainterMarkedAsDisabledSignsAsOne()
        {
            var label = new Layout.ArrangedNode<float>(Hoverable(0, 0, 100, 20).Node, new Rect<float>(0, 0, 100, 20));
            LayoutDamage.Signature(label, (10f, 10f)).Background.ShouldBe(Lit, "premise: it lights under the pointer");

            var marked = LayoutDamage.Signature(label with { IsDisabled = true }, (10f, 10f));
            marked.Background.ShouldBe(Plain, "and no node of a disabled row does");
            marked.Disabled.ShouldBeTrue();
        }

        [Fact]
        public void AnIdenticalFrameHasNoDamage()
        {
            // The case that has to be exactly zero, because it is the steady state: a frame drawn for
            // some other reason must not repaint anything it did not change.
            var frame = new[] { Text("Zoom 100%", 0, 0, 100, 20), Box(0, 20, 100, 40) };

            Damage(frame, frame).ShouldBeEmpty();
        }

        [Fact]
        public void ChangedTextDamagesOnlyItsOwnRect()
        {
            var before = new[] { Text("Stars", 0, 0, 100, 20), Text("HFR 3.7", 0, 30, 100, 20) };
            var after = new[] { Text("Stars: 5893", 0, 0, 100, 20), Text("HFR 3.7", 0, 30, 100, 20) };

            var damage = Damage(before, after);

            damage.Count.ShouldBe(1);
            damage[0].Y.ShouldBe(0f, "the unchanged second run must not be repainted");
        }

        /// <summary>
        /// Moving within a control changes nothing; crossing its edge changes two.
        /// </summary>
        /// <remarks>
        /// This is the behaviour the whole design is for, and it is not written anywhere as a rule -- it
        /// is what the diff says once hover is resolved into the signature.
        /// </remarks>
        [Fact]
        public void HoverDamagesOnlyOnTransitionNotOnMotion()
        {
            var tree = new[] { Hoverable(0, 0, 100, 40), Hoverable(0, 40, 100, 40) };

            // Two positions inside the SAME control: byte-identical resolved trees.
            Damage(tree, tree, (10f, 10f), (80f, 30f))
                .ShouldBeEmpty("moving inside one control must not repaint anything");

            // Across the boundary: the control being left and the one being entered.
            var crossing = Damage(tree, tree, (10f, 10f), (10f, 50f));
            crossing.Count.ShouldBe(2);

            // Entering from outside lights exactly one.
            Damage(tree, tree, null, (10f, 10f)).Count.ShouldBe(1);
        }

        /// <summary>A node declaring only <c>FocusHoverBackground</c> still damages on a pointer enter and leave.</summary>
        [Fact]
        public void FocusHoverOnlyNodeDamagesWhenThePointerEntersAndLeaves()
        {
            var node = Arranged(Layout.Builder.Text("row").Bg(Plain) with { FocusHoverBackground = Lit }, 0, 0, 100, 40);
            var tree = new[] { node };

            Damage(tree, tree, null, (10f, 10f)).Count.ShouldBe(1);
            Damage(tree, tree, (10f, 10f), null).Count.ShouldBe(1);
            Damage(tree, tree, (10f, 10f), (80f, 30f)).ShouldBeEmpty();
        }

        /// <summary>
        /// A node that VANISHED damages its old rect, which is the tooltip case.
        /// </summary>
        /// <remarks>
        /// A dismissed tooltip changes nothing in the current frame, so a diff that only walked the
        /// current tree would report no damage and leave it painted on screen forever. Its damage is
        /// entirely historical, which is why the rule is a symmetric difference rather than a forward
        /// comparison. Dropdowns and the split divider are the same shape.
        /// </remarks>
        [Fact]
        public void ADismissedTooltipDamagesTheRectItUsedToOccupy()
        {
            var withTooltip = new[] { Text("Open", 0, 0, 60, 20), Text("Open a file", 200, 300, 120, 24) };
            var without = new[] { Text("Open", 0, 0, 60, 20) };

            var damage = Damage(withTooltip, without);

            damage.Count.ShouldBe(1);
            damage[0].X.ShouldBe(200f);
            damage[0].Y.ShouldBe(300f);
        }

        [Fact]
        public void AnAppearedNodeDamagesItsNewRect()
        {
            var without = new[] { Text("Open", 0, 0, 60, 20) };
            var withTooltip = new[] { Text("Open", 0, 0, 60, 20), Text("Open a file", 200, 300, 120, 24) };

            var damage = Damage(without, withTooltip);

            damage.Count.ShouldBe(1);
            damage[0].X.ShouldBe(200f);
        }

        [Fact]
        public void AMovedNodeDamagesBothWhereItWasAndWhereItIs()
        {
            // Both rects, or the trail it left behind is never cleaned up.
            var before = new[] { Text("row", 0, 0, 100, 20) };
            var after = new[] { Text("row", 0, 40, 100, 20) };

            var damage = Damage(before, after);

            damage.Count.ShouldBe(2);
            damage.ShouldContain(r => r.Y == 0f);
            damage.ShouldContain(r => r.Y == 40f);
        }

        /// <summary>
        /// A handler difference is not a paint difference.
        /// </summary>
        /// <remarks>
        /// Node is a record carrying an Action, records compare delegates by reference, and trees are
        /// rebuilt every frame with fresh lambdas -- so comparing nodes directly would report the entire
        /// UI damaged on every single frame and the feature would be a pure cost. This is the test that
        /// says the signature excludes handlers on purpose.
        /// </remarks>
        [Fact]
        public void AFreshLambdaEachFrameIsNotDamage()
        {
            var before = new[] { Clickable(0, 0, 100, 40, _ => { }) };
            var after = new[] { Clickable(0, 0, 100, 40, _ => { }) };

            before[0].Node.ShouldNotBe(after[0].Node, "the premise: the nodes themselves differ");
            Damage(before, after).ShouldBeEmpty("but nothing about them paints differently");
        }

        [Fact]
        public void SizingAndPaddingAreNotDamageBecauseTheArrangementAlreadyIs()
        {
            // Two nodes that would arrange differently but were arranged into the SAME rect: the inputs
            // to arrangement are not paint inputs, and Bounds already carries the outcome.
            var before = new[] { Arranged(Layout.Builder.Text("x").WFixed(50f), 0, 0, 100, 20) };
            var after = new[] { Arranged(Layout.Builder.Text("x").WStar(2f).Pad(4f), 0, 0, 100, 20) };

            Damage(before, after).ShouldBeEmpty();
        }

        [Fact]
        public void AFillIsDamagedOnlyWhenItsOwnerSaysSo()
        {
            // A painter callback owns those pixels, so the tree cannot see them change -- an image pane
            // whose content was replaced looks identical here.
            var frame = new[] { Fill("image", 0, 0, 800, 600) };

            Damage(frame, frame, null, null, fillChanged: null)
                .ShouldBeEmpty("with nobody reporting, an unchanged tree is unchanged");

            var reported = Damage(frame, frame, null, null, fillChanged: key => key == "image");
            reported.Count.ShouldBe(1);
            reported[0].Width.ShouldBe(800f);

            Damage(frame, frame, null, null, fillChanged: key => key == "histogram")
                .ShouldBeEmpty("a different fill reporting must not damage this one");
        }

        [Fact]
        public void CoalesceMergesOverlappingRectsAndLeavesDisjointOnesAlone()
        {
            // Overlapping scissored passes paint the intersection twice, which for anything with
            // transparency is wrong rather than merely wasteful.
            var rects = new List<Rect<float>>
            {
                new Rect<float>(0, 0, 100, 100),
                new Rect<float>(50, 50, 100, 100),
                new Rect<float>(500, 500, 10, 10),
            };

            LayoutDamage.Coalesce(rects);

            rects.Count.ShouldBe(2);
            rects.ShouldContain(r => r.X == 0 && r.Y == 0 && r.Width == 150 && r.Height == 150);
            rects.ShouldContain(r => r.X == 500);
        }

        [Fact]
        public void CoalesceMergesAChainThatOnlyConnectsThroughAMiddleRect()
        {
            // A and C do not touch; both touch B. One pass over the list would leave A and C separate,
            // so the merge has to repeat until nothing overlaps.
            var rects = new List<Rect<float>>
            {
                new Rect<float>(0, 0, 20, 20),
                new Rect<float>(200, 0, 20, 20),
                new Rect<float>(10, 0, 195, 20),
            };

            LayoutDamage.Coalesce(rects);

            rects.Count.ShouldBe(1);
            rects[0].Width.ShouldBe(220f);
        }

        [Fact]
        public void ABorderColourOrWidthChangeDamagesTheNode()
        {
            var line = new RGBAColor32(200, 0, 0, 255);
            var plain = new[] { Arranged(Layout.Builder.Box(50, 50), 0, 0, 50, 50) };
            var bordered = new[] { Arranged(Layout.Builder.Box(50, 50).Border(line, 1f), 0, 0, 50, 50) };
            var recoloured = new[] { Arranged(Layout.Builder.Box(50, 50).Border(new RGBAColor32(0, 200, 0, 255), 1f), 0, 0, 50, 50) };
            var wider = new[] { Arranged(Layout.Builder.Box(50, 50).Border(line, 2f), 0, 0, 50, 50) };

            Damage(plain, bordered).ShouldNotBeEmpty("a border appearing paints");
            Damage(bordered, recoloured).ShouldNotBeEmpty("a colour change paints");
            Damage(bordered, wider).ShouldNotBeEmpty("a width change paints");
            Damage(bordered, bordered).ShouldBeEmpty();
        }

        [Fact]
        public void AnUnborderedNodesSignatureCarriesNoBorder()
        {
            var sig = LayoutDamage.Signature(Arranged(Layout.Builder.Box(10, 10), 0, 0, 10, 10), null);
            sig.Border.ShouldBeNull();
            sig.ShouldBe(sig with { Border = null });
        }

        // ---- the held press (Node.PressedBackground) and the hover underline ----

        private static readonly RGBAColor32 Down = new(0, 160, 60, 255);

        // A node with a pressed fill and no hover fill, so any damage below is the press's alone.
        private static Layout.ArrangedNode<float> Pressable()
            => Arranged(Layout.Builder.Box(50, 20).Bg(Plain).BgPressed(Down), 0, 0, 50, 20);

        private static List<Rect<float>> PressDamage(
            (float X, float Y)? beforePointer, (float X, float Y)? afterPointer,
            (float X, float Y)? beforePress, (float X, float Y)? afterPress,
            params Layout.ArrangedNode<float>[] frame)
        {
            var damage = new List<Rect<float>>();
            LayoutDamage.Compute(frame, frame, beforePointer, afterPointer, beforePress, afterPress, null, damage);
            return damage;
        }

        [Fact]
        public void APressThatStartsOnTheNodeDamagesIt()
        {
            var damage = PressDamage((10, 10), (10, 10), null, (10, 10), Pressable());
            damage.ShouldBe([new Rect<float>(0, 0, 50, 20)]);
        }

        [Fact]
        public void APressThatEndsOnTheNodeDamagesIt()
        {
            var damage = PressDamage((10, 10), (10, 10), (10, 10), null, Pressable());
            damage.ShouldBe([new Rect<float>(0, 0, 50, 20)]);
        }

        [Fact]
        public void APressDraggedOffTheNodeDamagesIt()
        {
            // Still held, the pointer leaves: the pressed fill goes, so the node repaints.
            var damage = PressDamage((10, 10), (90, 90), (10, 10), (10, 10), Pressable());
            damage.ShouldBe([new Rect<float>(0, 0, 50, 20)]);
        }

        [Fact]
        public void NoPressDamagesNothing()
        {
            PressDamage((10, 10), (10, 10), null, null, Pressable()).ShouldBeEmpty();
            // A press held elsewhere, the pointer over the node: neither pressed nor changed.
            PressDamage((10, 10), (10, 10), (90, 90), (90, 90), Pressable()).ShouldBeEmpty();
        }

        [Fact]
        public void ThePressAwareSignatureSignsAHeldPressDifferently()
        {
            var node = Pressable();
            LayoutDamage.Signature(node, (10, 10), (10, 10)).Background.ShouldBe(Down);
            LayoutDamage.Signature(node, (10, 10), null).Background.ShouldBe(Plain);
            LayoutDamage.Signature(node, (10, 10)).ShouldBe(LayoutDamage.Signature(node, (10, 10), null));
            // A disabled node is never pressed.
            LayoutDamage.Signature(Arranged(node.Node.Disabled("no"), 0, 0, 50, 20), (10, 10), (10, 10))
                .Background.ShouldBe(Plain);
        }

        [Fact]
        public void TheScopedSignatureShowsTheUnderlineOnlyWhenThePointerIsInTheScope()
        {
            var text = Arranged(Layout.Builder.Text("Docs").UnderlineOnHover(), 0, 0, 30, 20);
            var wide = new Rect<float>(0, 0, 60, 20);

            // Pointer outside the text's own rect but inside the wider scope (the link's region): underlined.
            var inScope = LayoutDamage.Signature(text, (45, 10), null, wide);
            var outOfScope = LayoutDamage.Signature(text, (90, 90), null, wide);
            inScope.ShouldNotBe(outOfScope);
            inScope.Caret.ShouldBe(1);
            outOfScope.Caret.ShouldBe(0);

            // The scope, not the node's own bounds, decides: the same pointer against the node's own rect is plain.
            LayoutDamage.Signature(text, (45, 10), null, text.Bounds).Caret.ShouldBe(0);
            // Without a scope the node's own bounds are the scope.
            LayoutDamage.Signature(text, (10, 10), null).ShouldBe(LayoutDamage.Signature(text, (10, 10), null, text.Bounds));
            // A disabled node is never underlined.
            LayoutDamage.Signature(Arranged(text.Node.Disabled("no"), 0, 0, 30, 20), (45, 10), null, wide)
                .Caret.ShouldBe(0);
        }

        [Fact]
        public void HoveringALinksArrowDamagesItsUnderlinedText()
        {
            // The link's region (depth 0) holds the underlined text and the arrow (depth 1): hovering the arrow shows
            // the text's underline, as the painter resolves it, so the text's rect is damage.
            var link = Arranged(Layout.Builder.HStack(Layout.Builder.Text("Docs"), Layout.Builder.Text("↗"))
                .Clickable(new HitResult.ButtonHit("Docs")), 0, 0, 60, 20);
            var text = Arranged(Layout.Builder.Text("Docs").UnderlineOnHover(), 0, 0, 30, 20) with { Depth = 1 };
            var arrow = Arranged(Layout.Builder.Text("↗"), 40, 0, 10, 20) with { Depth = 1 };

            var damage = PressDamage((90, 90), (45, 10), null, null, link, text, arrow);
            damage.ShouldContain(new Rect<float>(0, 0, 30, 20));

            // Outside the link's region the text does not change.
            PressDamage((90, 90), (95, 10), null, null, link, text, arrow).ShouldBeEmpty();
        }

        // ---- helpers ----

        private static List<Rect<float>> Damage(
            IReadOnlyList<Layout.ArrangedNode<float>> before,
            IReadOnlyList<Layout.ArrangedNode<float>> after,
            (float X, float Y)? beforePointer = null,
            (float X, float Y)? afterPointer = null,
            Func<string?, bool>? fillChanged = null)
        {
            var damage = new List<Rect<float>>();
            LayoutDamage.Compute(before, after, beforePointer, afterPointer, fillChanged, damage);
            return damage;
        }

        private static Layout.ArrangedNode<float> Arranged(Layout.Node node,
            float x, float y, float w, float h)
            => new Layout.ArrangedNode<float>(node, new Rect<float>(x, y, w, h));

        private static Layout.ArrangedNode<float> Text(string value, float x, float y, float w, float h)
            => Arranged(Layout.Builder.Text(value), x, y, w, h);

        private static Layout.ArrangedNode<float> Box(float x, float y, float w, float h)
            => Arranged(Layout.Builder.Box(w, h), x, y, w, h);

        private static Layout.ArrangedNode<float> Fill(string key, float x, float y, float w, float h)
            => Arranged(Layout.Builder.Fill(key: key), x, y, w, h);

        private static Layout.ArrangedNode<float> Hoverable(float x, float y, float w, float h)
            => Arranged(Layout.Builder.Text("btn").Bg(Plain) with { HoverBackground = Lit }, x, y, w, h);

        private static Layout.ArrangedNode<float> Clickable(float x, float y, float w, float h,
            Action<InputModifier> onClick)
            => Arranged(Layout.Builder.Text("btn") with { OnClick = onClick }, x, y, w, h);
    }
}
