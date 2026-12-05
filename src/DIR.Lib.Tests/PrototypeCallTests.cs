using DIR.Lib.Prototyping;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// <c>call:&lt;name&gt;</c> (#368) driven the way a host drives it: through <see cref="InputRouter"/> over a
/// <see cref="PrototypePlayer{TSurface}"/>. A call reports with its name, the node's id and the screen's id, and
/// changes no state and no screen.
/// </summary>
public sealed class PrototypeCallTests
{
    private const string Doc = """
        { "width": 300, "height": 300, "entry": "home", "screens": [ { "id": "home", "root": {
          "kind": "vstack", "children": [
            { "kind": "button", "id": "save", "text": "Save", "action": "call:save" },
            { "kind": "button", "id": "quiet", "text": "Quiet" },
            { "kind": "button", "key": "nav", "text": "Nav", "action": "goto:other" },
            { "kind": "button", "text": "Anon", "key": "anon", "action": "call:anon" },
            { "kind": "text", "id": "label", "text": "Open me", "doubleAction": "call:open" },
            { "kind": "tree", "bind": "sel", "children": [
              { "kind": "treeRow", "id": "row1", "key": "a", "text": "A", "doubleAction": "call:open" },
              { "kind": "treeRow", "id": "row2", "key": "b", "text": "B", "trailingIcon": "Pin", "trailingAction": "call:pin" } ] } ] } },
          { "id": "other", "root": { "kind": "vstack", "children": [] } } ] }
        """;

    private sealed class Rig
    {
        private readonly RectF32 _bounds = new(0, 0, 300, 300);

        public Rig()
        {
            var result = Prototype.Load(Doc);
            result.Problems.ShouldBeEmpty();
            Player = new PrototypePlayer<RgbaImage>(new DeclarationStubRenderer(300, 300), result.Document!,
                PrototypeKit.Theme, "stub.ttf");
            Router = new InputRouter(Player.Ui, new BackgroundTaskTracker(), () => { }) { Widgets = () => [Player] };
            Player.Called += Calls.Add;
            Player.State.Changed += () => Changes++;
            Paint();
        }

        public List<PrototypeCall> Calls { get; } = [];

        public int Changes { get; private set; }

        public PrototypePlayer<RgbaImage> Player { get; }

        public InputRouter Router { get; }

        public void Paint()
        {
            Player.Render(_bounds);
            Router.AfterPaint();
        }

        public void Key(InputKey key)
        {
            Router.Handle(new InputEvent.KeyDown(key));
            Paint();
        }

        public ClickableRegion Region(Func<HitResult, bool> match)
            => Player.GetRegisteredRegions().First(r => r.Result is { } hit && match(hit));

        public void Press(ClickableRegion r, int clicks)
        {
            var x = r.X + r.Width / 2f;
            var y = r.Y + r.Height / 2f;
            Router.Handle(new InputEvent.MouseMove(x, y));
            Paint();
            Router.Handle(new InputEvent.MouseDown(x, y, MouseButton.Left, InputModifier.None, clicks));
            Router.Handle(new InputEvent.MouseUp(x, y, MouseButton.Left));
            Paint();
        }

        public void AssertNothingMoved()
        {
            Changes.ShouldBe(0);
            Player.CurrentScreen.Id.ShouldBe("home");
        }
    }

    [Fact]
    public void AClickedButtonCallsWithItsIdAndScreen()
    {
        var rig = new Rig();
        rig.Press(rig.Region(h => h is HitResult.ButtonHit { Action: "save" }), 1);
        var call = rig.Calls.ShouldHaveSingleItem();
        call.Name.ShouldBe("save");
        call.NodeId.ShouldBe("save");
        call.ScreenId.ShouldBe("home");
        rig.AssertNothingMoved();
    }

    [Fact]
    public void ADoubleClickRunsADoubleActionCall()
    {
        var rig = new Rig();
        rig.Press(rig.Region(h => h is HitResult.ButtonHit { Action: "label" }), 2);
        var call = rig.Calls.ShouldHaveSingleItem();
        (call.Name, call.NodeId, call.ScreenId).ShouldBe(("open", "label", "home"));
        rig.AssertNothingMoved();
    }

    [Fact]
    public void EnterOnATreeRowRunsItsDoubleActionCall()
    {
        var rig = new Rig();
        rig.Key(InputKey.Down);
        rig.Key(InputKey.Enter);
        var call = rig.Calls.ShouldHaveSingleItem();
        (call.Name, call.NodeId, call.ScreenId).ShouldBe(("open", "row1", "home"));
        rig.Player.CurrentScreen.Id.ShouldBe("home");
    }

    [Fact]
    public void ACallOnANodeWithNoIdHasNoNodeId()
    {
        var rig = new Rig();
        rig.Press(rig.Region(h => h is HitResult.ButtonHit { Action: "anon" }), 1);
        var call = rig.Calls.ShouldHaveSingleItem();
        call.Name.ShouldBe("anon");
        call.NodeId.ShouldBeNull();
        rig.AssertNothingMoved();
    }

    [Fact]
    public void ATrailingActionCallCarriesTheRowsId()
    {
        var rig = new Rig();
        // The trailing icon is revealed only while its row is hovered, so the pointer goes to row 2 first.
        var row = rig.Player.GetRegisteredRegions().Where(r => r.Result is HitResult.ListItemHit).ElementAt(1);
        rig.Router.Handle(new InputEvent.MouseMove(row.X + 4f, row.Y + row.Height / 2f));
        rig.Paint();
        rig.Press(rig.Region(h => h is HitResult.ButtonHit { Action: var id } && id.StartsWith("tree-trailing:", StringComparison.Ordinal)), 1);
        var call = rig.Calls.ShouldHaveSingleItem();
        (call.Name, call.NodeId, call.ScreenId).ShouldBe(("pin", "row2", "home"));
        rig.AssertNothingMoved();
    }

    [Fact]
    public void AButtonWithAnIdAndNoActionCallsNothing()
    {
        var rig = new Rig();
        rig.Press(rig.Region(h => h is HitResult.ButtonHit { Action: "quiet" }), 1);
        rig.Calls.ShouldBeEmpty();
        rig.AssertNothingMoved();
    }

    [Theory]
    [InlineData("call:", "$.screens[0].root.action")]
    [InlineData("call:a b", "$.screens[0].root.action")]
    public void AMalformedCallIsReportedAtTheActionPath(string action, string path)
    {
        var json = "{ \"width\": 100, \"height\": 100, \"entry\": \"s\", \"screens\": [ { \"id\": \"s\", \"root\": "
            + "{ \"kind\": \"text\", \"text\": \"x\", \"action\": \"" + action + "\" } } ] }";
        var problems = Prototype.Load(json).Problems;
        problems.ShouldHaveSingleItem().ToString().ShouldStartWith(path + ": call needs a name");
    }

    [Fact]
    public void AWellFormedCallNameLoads()
    {
        var json = "{ \"width\": 100, \"height\": 100, \"entry\": \"s\", \"screens\": [ { \"id\": \"s\", \"root\": "
            + "{ \"kind\": \"text\", \"text\": \"x\", \"action\": \"call:a-b_2\" } } ] }";
        Prototype.Load(json).Problems.ShouldBeEmpty();
    }
}
