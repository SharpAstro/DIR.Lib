using DIR.Lib.Prototyping;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// The player driven the way a host drives a widget: painted through <see cref="RgbaImageRenderer"/>, then pressed
/// and released through <see cref="InputRouter"/> at points read off the regions the paint registered.
/// </summary>
public sealed class PrototypePlayerTests
{
    private sealed class Rig
    {
        private readonly RectF32 _bounds;

        public Rig(uint width = 360, uint height = 640)
        {
            _bounds = new RectF32(0, 0, width, height);
            Player = new PrototypePlayer<RgbaImage>(new DeclarationStubRenderer(width, height),
                PrototypeKit.Sample(), PrototypeKit.Theme, "stub.ttf");
            Router = new InputRouter(Player.Ui, new BackgroundTaskTracker(), () => { }) { Widgets = () => [Player] };
            Paint();
        }

        public PrototypePlayer<RgbaImage> Player { get; }

        public InputRouter Router { get; }

        public void Paint() => Player.Render(_bounds);

        public ClickableRegion Region(Func<HitResult, bool> match)
            => Player.GetRegisteredRegions().Single(r => r.Result is { } hit && match(hit));

        public ClickableRegion Button(string action)
            => Region(h => h is HitResult.ButtonHit b && b.Action == action);

        /// <summary>A press and release at the centre of a region, then the next frame.</summary>
        public void Click(ClickableRegion region)
        {
            var x = region.X + region.Width / 2f;
            var y = region.Y + region.Height / 2f;
            Router.Handle(new InputEvent.MouseDown(x, y, MouseButton.Left, InputModifier.None, 1));
            Router.Handle(new InputEvent.MouseUp(x, y, MouseButton.Left));
            Paint();
        }

        public void Click(string action) => Click(Button(action));
    }

    [Fact]
    public void ThePlayerStartsOnTheEntryScreen()
    {
        var rig = new Rig();
        rig.Player.CurrentScreen.Id.ShouldBe("home");
        rig.Player.State.Has("dialog").ShouldBeFalse();
    }

    [Fact]
    public void GotoMovesBetweenTheSamplesScreens()
    {
        var rig = new Rig();
        var seen = new List<string>();
        rig.Player.ScreenChanged += s => seen.Add(s.Id);

        rig.Click("toForm");
        rig.Player.CurrentScreen.Id.ShouldBe("form");
        rig.Click("formBack");
        rig.Player.CurrentScreen.Id.ShouldBe("home");
        rig.Click("toAbout");
        rig.Player.CurrentScreen.Id.ShouldBe("about");
        rig.Click("aboutBack");

        seen.ShouldBe(["form", "home", "about", "home"]);
    }

    [Fact]
    public void GotoByIdRefusesAScreenThatDoesNotExist()
    {
        var rig = new Rig();
        rig.Player.Goto("nowhere").ShouldBeFalse();
        rig.Player.CurrentScreen.Id.ShouldBe("home");
        rig.Player.Goto("about").ShouldBeTrue();
        rig.Player.CurrentScreen.Id.ShouldBe("about");
    }

    [Fact]
    public void ATabSetsStateAndTheWhenContentFollows()
    {
        var rig = new Rig();
        PrototypeKit.Texts(rig.Player.BuildTree()).ShouldContain("Summary content");
        PrototypeKit.Texts(rig.Player.BuildTree()).ShouldNotContain("Details content");

        rig.Click(rig.Region(h => h is HitResult.ButtonHit { Action: "tabDetails" }));
        rig.Player.State.Get("details").ShouldBe("true");
        PrototypeKit.Texts(rig.Player.BuildTree()).ShouldContain("Details content");
        PrototypeKit.Texts(rig.Player.BuildTree()).ShouldNotContain("Summary content");

        rig.Click(rig.Region(h => h is HitResult.ButtonHit { Action: "tabSummary" }));
        rig.Player.State.Get("details").ShouldBe("false");
        PrototypeKit.Texts(rig.Player.BuildTree()).ShouldContain("Summary content");
    }

    [Fact]
    public void ToggleOpensTheModalAndItDismissesFromItsButtonAndItsScrim()
    {
        var rig = new Rig();
        rig.Player.Ui.PaintedModal.ShouldBeNull();

        rig.Click(rig.Region(h => h is HitResult.ButtonHit { Action: "openDialog" }));
        rig.Player.State.GetBool("dialog").ShouldBeTrue();
        rig.Player.Ui.PaintedModal.ShouldNotBeNull("the card is a declared modal");

        // Open: the page behind is out of reach, the card's own button is not.
        rig.Click(rig.Region(h => h is HitResult.ButtonHit { Action: "closeDialog" }));
        rig.Player.State.GetBool("dialog").ShouldBeFalse();
        rig.Player.Ui.PaintedModal.ShouldBeNull();

        // Reopen and dismiss by pressing the scrim, outside the card.
        rig.Click(rig.Region(h => h is HitResult.ButtonHit { Action: "openDialog" }));
        rig.Player.State.GetBool("dialog").ShouldBeTrue();
        rig.Router.Handle(new InputEvent.MouseDown(359f, 639f, MouseButton.Left, InputModifier.None, 1));
        rig.Router.Handle(new InputEvent.MouseUp(359f, 639f, MouseButton.Left));
        rig.Paint();
        rig.Player.State.GetBool("dialog").ShouldBeFalse();
    }

    [Fact]
    public void TypingIntoTheBoundTextInputUpdatesState()
    {
        var rig = new Rig();
        rig.Player.Goto("form");
        rig.Paint();

        rig.Click(rig.Region(h => h is HitResult.TextInputHit));
        rig.Router.Handle(new InputEvent.TextInput("Ada")).ShouldBeTrue();
        rig.Paint();

        rig.Player.State.Get("name").ShouldBe("Ada");
        rig.Player.TreeBuilder.InputFor("name").Text.ShouldBe("Ada");
    }

    [Fact]
    public void ABoundCheckboxChangesStateAndRevealsItsWhenNode()
    {
        var rig = new Rig();
        rig.Player.Goto("form");
        rig.Paint();
        PrototypeKit.Texts(rig.Player.BuildTree()).ShouldNotContain("Notifications are on");

        rig.Click("Notify me");

        rig.Player.State.GetBool("notify").ShouldBeTrue();
        PrototypeKit.Texts(rig.Player.BuildTree()).ShouldContain("Notifications are on");
    }

    [Fact]
    public void TheDesignSizeScalesToALargerSurfaceAndClicksStillLand()
    {
        var rig = new Rig(720, 1280);
        var (rect, scale) = rig.Player.Fit(new RectF32(0, 0, 720, 1280));
        scale.X.ShouldBe(2f);
        rect.Width.ShouldBe(720f);

        var region = rig.Button("toForm");
        region.X.ShouldBeGreaterThan(0f);
        region.Height.ShouldBeGreaterThan(14f, "design units were scaled to surface units");
        rig.Click(region);
        rig.Player.CurrentScreen.Id.ShouldBe("form");
    }

    [Fact]
    public void ASurfaceOfAnotherShapeIsLetterboxed()
    {
        var rig = new Rig();
        var (rect, scale) = rig.Player.Fit(new RectF32(0, 0, 720, 640));
        scale.X.ShouldBe(1f);
        rect.Width.ShouldBe(360f);
        rect.X.ShouldBe(180f, "centred");
    }

    private const string WideScreenJson = """
        { "width": 360, "height": 640, "entry": "a", "screens": [ { "id": "a", "root": {
          "kind": "hstack", "gap": 0, "background": "PanelBg", "children": [
            { "kind": "button", "text": "Near", "action": "set:inside=true" },
            { "kind": "box", "width": 600, "height": 40, "color": "Accent" },
            { "kind": "button", "text": "Far", "action": "set:outside=true" } ] } } ] }
        """;

    [Fact]
    public void ValueChangedNamesTheChangedValueAndIsQuietWhenNothingChanged()
    {
        var state = new PrototypeState();
        var names = new List<string>();
        var changed = 0;
        state.ValueChanged += names.Add;
        state.Changed += () => changed++;

        state.Set("a", "1");
        state.Set("a", "1");
        state.Set("b", true);
        state.SetQuietly("c", "x");

        names.ShouldBe(["a", "b"]);
        changed.ShouldBe(2);
    }

    [Fact]
    public void TwoPlayersOverOneStateShareItsValues()
    {
        var loaded = Prototype.Load(WideScreenJson);
        loaded.Problems.ShouldBeEmpty();
        var state = new PrototypeState();
        var faces = new PrototypeFaces { Regular = "stub.ttf" };
        var one = new PrototypePlayer<RgbaImage>(new DeclarationStubRenderer(1000, 700), loaded.Document!, PrototypeKit.Theme, faces, state);
        var two = new PrototypePlayer<RgbaImage>(new DeclarationStubRenderer(1000, 700), loaded.Document!, PrototypeKit.Theme, faces, state);

        one.State.ShouldBeSameAs(state);
        two.State.ShouldBeSameAs(state);
        one.State.Set("inside", true);
        two.State.GetBool("inside").ShouldBeTrue();
    }

    [Fact]
    public void RenderClipsDrawingAndHitsToTheFittedRect()
    {
        var bounds = new RectF32(320, 30, 360, 640);
        var renderer = new DeclarationStubRenderer(1000, 700);
        var bare = new DeclarationStubRenderer(1000, 700);
        var loaded = Prototype.Load(WideScreenJson);
        loaded.Problems.ShouldBeEmpty();
        var player = new PrototypePlayer<RgbaImage>(renderer, loaded.Document!, PrototypeKit.Theme, "stub.ttf");
        var router = new InputRouter(player.Ui, new BackgroundTaskTracker(), () => { }) { Widgets = () => [player] };

        renderer.ClipDepth.ShouldBe(0);
        player.Render(bounds);
        renderer.ClipDepth.ShouldBe(0, "the clip is pushed and popped");

        // Every pixel outside the fitted rect is as the bare surface left it.
        var got = renderer.Surface.Pixels;
        var want = bare.Surface.Pixels;
        var changedInside = false;
        for (var y = 0; y < 700; y++)
        {
            for (var x = 0; x < 1000; x++)
            {
                var o = (y * 1000 + x) * 4;
                var same = got.AsSpan(o, 4).SequenceEqual(want.AsSpan(o, 4));
                var inside = x >= 320 && x < 680 && y >= 30 && y < 670;
                if (inside) changedInside |= !same;
                else same.ShouldBeTrue($"pixel {x},{y} outside the rect was painted");
            }
        }
        changedInside.ShouldBeTrue("something was drawn inside the rect");

        // The far button is laid out past the rect's right edge: no press reaches it.
        player.GetRegisteredRegions().Where(r => r.Result is HitResult.ButtonHit { Action: "set:outside=true" })
            .ShouldBeEmpty("a control wholly outside the rect registers no region");
        var near = player.GetRegisteredRegions().Single(r => r.Result is HitResult.ButtonHit { Action: "set:inside=true" });
        near.X.ShouldBeGreaterThanOrEqualTo(320f);
        var cx = near.X + near.Width / 2f;
        var cy = near.Y + near.Height / 2f;

        // Where the far button is laid out: the row has no gap, so it starts right after the near button and the
        // 600-wide box, on the near button's line. The press is aimed inside it, so without the clip it would land
        // on the far button's own region (not the box's), and only the clip keeps it from firing.
        var farX = near.X + near.Width + 600f;
        farX.ShouldBeGreaterThanOrEqualTo(680f, "the far button lies wholly outside the fitted rect");
        router.Handle(new InputEvent.MouseDown(farX + 2f, cy, MouseButton.Left, InputModifier.None, 1));
        router.Handle(new InputEvent.MouseUp(farX + 2f, cy, MouseButton.Left));
        player.Render(bounds);
        player.State.GetBool("outside").ShouldBeFalse();

        router.Handle(new InputEvent.MouseDown(cx, cy, MouseButton.Left, InputModifier.None, 1));
        router.Handle(new InputEvent.MouseUp(cx, cy, MouseButton.Left));
        player.Render(bounds);
        player.State.GetBool("inside").ShouldBeTrue();
    }

    private const string StraddleJson = """
        { "width": 360, "height": 640, "entry": "a", "screens": [ { "id": "a", "root": {
          "kind": "hstack", "gap": 0, "background": "PanelBg", "children": [
            { "kind": "box", "width": 340, "height": 40, "color": "Accent" },
            { "kind": "button", "text": "Edge of the screen", "action": "set:edge=true" } ] } } ] }
        """;

    [Fact]
    public void RenderTrimsARegionThatStraddlesTheFittedRect()
    {
        var bounds = new RectF32(320, 30, 360, 640);
        var renderer = new DeclarationStubRenderer(1000, 700);
        var loaded = Prototype.Load(StraddleJson);
        loaded.Problems.ShouldBeEmpty();
        var player = new PrototypePlayer<RgbaImage>(renderer, loaded.Document!, PrototypeKit.Theme, "stub.ttf");
        var router = new InputRouter(player.Ui, new BackgroundTaskTracker(), () => { }) { Widgets = () => [player] };
        player.Render(bounds);

        // The button starts inside the rect (at 320 + 340) and runs past its right edge (680): its region is cut there.
        var edge = player.GetRegisteredRegions().Single(r => r.Result is HitResult.ButtonHit { Action: "set:edge=true" });
        edge.X.ShouldBe(660f, 0.5f);
        (edge.X + edge.Width).ShouldBe(680f, 0.5f, "the region ends at the rect's right edge");
        var cy = edge.Y + edge.Height / 2f;

        // A press on the part laid out past the edge does not reach it.
        router.Handle(new InputEvent.MouseDown(690f, cy, MouseButton.Left, InputModifier.None, 1));
        router.Handle(new InputEvent.MouseUp(690f, cy, MouseButton.Left));
        player.Render(bounds);
        player.State.GetBool("edge").ShouldBeFalse();

        // A press on the part inside the rect does.
        router.Handle(new InputEvent.MouseDown(670f, cy, MouseButton.Left, InputModifier.None, 1));
        router.Handle(new InputEvent.MouseUp(670f, cy, MouseButton.Left));
        player.Render(bounds);
        player.State.GetBool("edge").ShouldBeTrue();
    }
}
