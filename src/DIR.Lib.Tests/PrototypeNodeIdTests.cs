using DIR.Lib.Layout;
using DIR.Lib.Prototyping;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>Node ids (#368): the loader checks them, the builder carries them as Node.Id and as a clickable node's hit.</summary>
public class PrototypeNodeIdTests
{
    private static PrototypeLoadResult Load(string rootJson)
        => Prototype.Load($$"""{ "width": 360, "height": 640, "entry": "a", "screens": [ { "id": "a", "root": {{rootJson}} } ] }""");

    private static string Pair(string first, string second)
        => $$"""{ "kind": "vstack", "children": [ {{first}}, {{second}} ] }""";

    [Fact]
    public void ARepeatedIdIsOneProblemAtTheSecondNode()
    {
        var r = Load(Pair("""{ "kind": "text", "text": "a", "id": "x" }""", """{ "kind": "text", "text": "b", "id": "x" }"""));
        var problem = r.Problems.ShouldHaveSingleItem();
        problem.Path.ShouldBe("$.screens[0].root.children[1].id");
        problem.Message.ShouldBe("duplicate id 'x' on this screen");
    }

    [Theory]
    [InlineData("\"a b\"")]
    [InlineData("\"x.y\"")]
    [InlineData("\"é\"")]
    [InlineData("\"\"")]
    [InlineData("5")]
    public void AMalformedIdIsAProblemAtItsPath(string idJson)
    {
        var r = Load($$"""{ "kind": "text", "text": "a", "id": {{idJson}} }""");
        r.Problems.ShouldHaveSingleItem().Path.ShouldBe("$.screens[0].root.id");
    }

    [Theory]
    [InlineData("save")]
    [InlineData("a-b_2")]
    [InlineData("2fa")]
    public void AValidIdLoadsOntoTheNode(string id)
    {
        var r = Load($$"""{ "kind": "text", "text": "a", "id": "{{id}}" }""");
        r.Problems.ShouldBeEmpty();
        r.Document!.Screens[0].Root.Id.ShouldBe(id);
    }

    [Fact]
    public void AnIdEqualToAnotherNodesKeyIsAProblemEitherWayRound()
    {
        var keyFirst = Load(Pair("""{ "kind": "text", "text": "a", "key": "k" }""", """{ "kind": "text", "text": "b", "id": "k" }"""));
        keyFirst.Problems.ShouldHaveSingleItem().Path.ShouldBe("$.screens[0].root.children[1].id");

        var idFirst = Load(Pair("""{ "kind": "text", "text": "a", "id": "k" }""", """{ "kind": "text", "text": "b", "key": "k" }"""));
        idFirst.Problems.ShouldHaveSingleItem().Path.ShouldBe("$.screens[0].root.children[1].key");
    }

    [Fact]
    public void OneNodeMayUseTheSameWordAsIdAndKey()
        => Load("""{ "kind": "text", "text": "a", "id": "k", "key": "k" }""").Problems.ShouldBeEmpty();

    [Fact]
    public void ATextNodeWithAnIdIsFoundByWalk()
    {
        var tree = PrototypeKit.Build(Pair("""{ "kind": "text", "text": "hello", "id": "greeting" }""", """{ "kind": "text", "text": "other" }"""));
        PrototypeKit.Walk(tree).Where(n => n.Id == "greeting").ShouldHaveSingleItem().Hit.ShouldBeNull();
    }

    [Fact]
    public void AClickableNodeTakesButtonHitOfItsId()
    {
        var button = PrototypeKit.Build("""{ "kind": "button", "text": "Save", "action": "toggle:x", "key": "k", "id": "save" }""");
        PrototypeKit.Walk(button).Single(n => n.Id == "save" && n.Hit is not null).Hit.ShouldBe(new HitResult.ButtonHit("save"));

        var text = PrototypeKit.Build("""{ "kind": "text", "text": "t", "action": "toggle:x", "id": "tap" }""");
        text.Id.ShouldBe("tap");
        text.Hit.ShouldBe(new HitResult.ButtonHit("tap"));

        var dbl = PrototypeKit.Build("""{ "kind": "text", "text": "t", "doubleAction": "toggle:x", "id": "dbl" }""");
        dbl.Hit.ShouldBe(new HitResult.ButtonHit("dbl"));
    }

    [Fact]
    public void ATreeRowKeepsItsListHitAndCarriesTheId()
    {
        var tree = PrototypeKit.Build("""
            { "kind": "tree", "bind": "sel", "children": [
              { "kind": "treeRow", "key": "r1", "text": "Row", "id": "row-one" } ] }
            """);
        var row = PrototypeKit.Walk(tree).First(n => n.Id == "row-one");
        row.Hit.ShouldBeOfType<HitResult.ListItemHit>();
    }

    [Fact]
    public void WithIdNamesTheNarrowAndCellForms()
    {
        var node = Builder.Text("full").OrWhenNarrow(Builder.Text("narrow")).OrInCells(Builder.Text("cell").OrWhenNarrow(Builder.Text("cell-narrow")));
        var named = node.WithId("n");
        named.Id.ShouldBe("n");
        named.NarrowForm!.Id.ShouldBe("n");
        named.CellForm!.Id.ShouldBe("n");
        named.CellForm!.NarrowForm!.Id.ShouldBe("n");
    }
}
