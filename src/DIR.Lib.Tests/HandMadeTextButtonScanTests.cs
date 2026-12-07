using System;
using System.IO;
using System.Linq;
using DIR.Lib.Testing;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>
/// The shared hand-made text button scan (#395): every planted case of tianwen's and pilot's copies, the marker
/// overload, the list checks on hand-made counts, and the source file walk in a temp folder. In memory or a temp
/// folder, no process, no wait.
/// </summary>
public class HandMadeTextButtonScanTests
{
    private static readonly string[] OneMarker = [".Clickable("];

    [Theory]
    [InlineData(".Clickable")]
    [InlineData(".Follows")]
    [InlineData(".Pressable")]
    public void FlagsAPlantedTextButtonOnEachMarker(string call)
    {
        var planted = $$"""
            var node = Layout.Builder.Text("Go", 12f, color, TextAlign.Center, TextAlign.Center)
                .Bg(bg).BgHover(Hover(bg))
                {{call}}(new HitResult.ButtonHit("X"), _ => Go());
            """;

        HandMadeTextButtonScan.FindHandMadeTextButtons(planted)
            .ShouldBe([new HandMadeTextButtonScan.Site(3, "\"X\"")]);
    }

    [Fact]
    public void FlagsAHelperThatBuildsOne()
    {
        const string planted = """
            Layout.Node Btn(string label, string action, Action<InputModifier> onClick) =>
                Layout.Builder.Text(label, 12f, c, TextAlign.Center, TextAlign.Center)
                    .Bg(bg).Clickable(new HitResult.ButtonHit(action), onClick);
            """;

        HandMadeTextButtonScan.FindHandMadeTextButtons(planted).Select(s => s.HitArgument).ShouldBe(["action"]);
    }

    [Fact]
    public void FlagsAHandMadeButtonHeldInALocal()
    {
        const string planted = """
            var node = Layout.Builder.Text(label, 12f, text, TextAlign.Center, TextAlign.Center).Pad(10f, 0f).Bg(fill);
            return node
                .WithTooltip(tip)
                .Follows(new HitResult.ButtonHit(action), _ => click());
            """;

        HandMadeTextButtonScan.FindHandMadeTextButtons(planted).Select(s => s.HitArgument).ShouldBe(["action"]);
    }

    [Fact]
    public void FlagsAReassignedLocal()
    {
        const string reassigned = """
            Layout.Node pill;
            pill = Layout.Builder.Text(label, 12f, c).Pad(10f, 4f);
            pill = pill.BgHover(h).Follows(new HitResult.ButtonHit(action), _ => click());
            """;

        HandMadeTextButtonScan.FindHandMadeTextButtons(reassigned).Select(s => s.HitArgument).ShouldBe(["action"]);
    }

    [Fact]
    public void FlagsAPillMadeInOneBranchAndMadeClickableAfterIt()
    {
        // The shape of a pill built in an if and an else, then made clickable from itself.
        const string planted = """
            Layout.Node pill;
            if (wrap)
            {
                pill = Layout.Builder.Grid(3, a, b, c).Pad(0f, 4f).Bg(fill);
            }
            else
            {
                pill = Layout.Builder.Text(working ? $"{label} …" : label, 12f, textColor, TextAlign.Center).Pad(10f, 4f).WAuto().Bg(fill);
            }
            if (action is not null)
            {
                pill = pill.BgHover(tint?.Hover ?? UiThemes.NeutralNow.Hover).Follows(new HitResult.ButtonHit(action), _ => onClick?.Invoke());
            }
            """;

        HandMadeTextButtonScan.FindHandMadeTextButtons(planted).Select(s => s.HitArgument).ShouldBe(["action"]);
    }

    [Fact]
    public void PassesALocalThatIsABuilderButton()
    {
        const string planted = """
            var node = Layout.Builder.Button("Go", Layout.ButtonKind.Standard, () => Go(), theme);
            node = node.Follows(new HitResult.ButtonHit("X"), _ => Go());
            """;

        HandMadeTextButtonScan.FindHandMadeTextButtons(planted).ShouldBeEmpty();
    }

    [Fact]
    public void PassesABuilderButtonAnIconAndASlotHit()
    {
        const string planted = """
            var node = Layout.Builder.Button("Go", hit: new HitResult.ButtonHit("X"), onClick: _ => Go());
            var other = Layout.Builder.Icon(kind, 12f, c).Clickable(new HitResult.ButtonHit("Y"), _ => Go());
            var row = Layout.Builder.HStack(a, b).Clickable(new HitResult.SlotHit<int>(1), null);
            var slot = Layout.Builder.Text("x", 12f, c).Follows(new HitResult.SlotHit<int>(2), null);
            """;

        HandMadeTextButtonScan.FindHandMadeTextButtons(planted).ShouldBeEmpty();
    }

    [Fact]
    public void AMarkerLeftOutIsNotSeen()
    {
        const string planted = """
            var a = Layout.Builder.Text("A", 12f, c).Clickable(new HitResult.ButtonHit("a"), _ => A());
            var b = Layout.Builder.Text("B", 12f, c).Follows(new HitResult.ButtonHit("b"), _ => B());
            var c2 = Layout.Builder.Text("C", 12f, c).Pressable(new HitResult.ButtonHit("c"), _ => C());
            """;

        HandMadeTextButtonScan.FindHandMadeTextButtons(planted, OneMarker).Select(s => s.HitArgument).ShouldBe(["\"a\""]);
        HandMadeTextButtonScan.FindHandMadeTextButtons(planted).Select(s => s.HitArgument)
            .ShouldBe(["\"a\"", "\"b\"", "\"c\""], ignoreOrder: true);
    }

    [Theory]
    [InlineData(".Clickable")]
    [InlineData("Clickable(")]
    [InlineData("")]
    public void AMarkerWithoutItsDotAndParenthesisIsRefused(string marker)
    {
        Should.Throw<ArgumentException>(() => HandMadeTextButtonScan.FindHandMadeTextButtons("x", [marker]));
    }

    [Fact]
    public void FlagsATextLeafMadeThroughALowercaseBuilder()
    {
        const string planted = """
            var node = b.Text("Go", 12f, c).Bg(bg).Clickable(new HitResult.ButtonHit("X"), _ => Go());
            var other = builder.Text("Go", 12f, c).Follows(new HitResult.ButtonHit("Y"), _ => Go());
            var button = b.Button("Go", hit: new HitResult.ButtonHit("Z"), onClick: _ => Go());
            """;

        HandMadeTextButtonScan.FindHandMadeTextButtons(planted).Select(s => s.HitArgument)
            .ShouldBe(["\"X\"", "\"Y\""], ignoreOrder: true);
    }

    [Fact]
    public void CountSitesTakesMarkers()
    {
        var dir = Path.Combine(Path.GetTempPath(), "dirlib-scan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, "A.cs");
            File.WriteAllText(file, """
                var a = Layout.Builder.Text("A", 12f, c).Clickable(new HitResult.ButtonHit("a"), _ => A());
                var b = Layout.Builder.Text("B", 12f, c).Pressable(new HitResult.ButtonHit("b"), _ => B());
                """);

            HandMadeTextButtonScan.CountSites([file]).Count.ShouldBe(2);
            HandMadeTextButtonScan.CountSites([file], OneMarker).ShouldBe(new System.Collections.Generic.Dictionary<string, int> { ["A.cs|\"a\""] = 1 });
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void TallyCountsARepeatedPairOncePerLine()
    {
        var tally = HandMadeTextButtonScan.Tally([("A.cs", "x"), ("A.cs", "x"), ("B.cs", "y")]);

        tally.ShouldBe(new System.Collections.Generic.Dictionary<string, int> { ["A.cs|x"] = 2, ["B.cs|y"] = 1 });
    }

    [Fact]
    public void UnlistedNamesEachKeyFoundMoreOftenThanListed()
    {
        var counts = HandMadeTextButtonScan.Tally([("A.cs", "\"go\""), ("A.cs", "\"go\""), ("B.cs", "a || b"), ("C.cs", "ok")]);
        var allowed = HandMadeTextButtonScan.Tally([("A.cs", "\"go\""), ("C.cs", "ok"), ("D.cs", "gone")]);

        HandMadeTextButtonScan.Unlisted(counts, allowed).ShouldBe(
        [
            "(\"A.cs\", \"\\\"go\\\"\") = 2 (listed 1)",
            "(\"B.cs\", \"a || b\") = 1 (listed 0)",
        ]);
    }

    [Fact]
    public void UnlistedIsEmptyWhenEverySiteIsListed()
    {
        var counts = HandMadeTextButtonScan.Tally([("A.cs", "x")]);

        HandMadeTextButtonScan.Unlisted(counts, HandMadeTextButtonScan.Tally([("A.cs", "x"), ("B.cs", "y")])).ShouldBeEmpty();
    }

    [Fact]
    public void StaleNamesEachListedKeyFoundLessOftenThanListed()
    {
        var counts = HandMadeTextButtonScan.Tally([("A.cs", "x"), ("C.cs", "z"), ("C.cs", "z")]);
        var allowed = HandMadeTextButtonScan.Tally([("A.cs", "x"), ("A.cs", "x"), ("B.cs", "y"), ("C.cs", "z")]);

        HandMadeTextButtonScan.Stale(counts, allowed).ShouldBe(
        [
            "(\"A.cs\", \"x\") lists 2, the scan finds 1",
            "(\"B.cs\", \"y\") lists 1, the scan finds 0",
        ]);
    }

    [Fact]
    public void StaleIsEmptyWhenNoListedKeyIsOver()
    {
        var counts = HandMadeTextButtonScan.Tally([("A.cs", "x"), ("A.cs", "x"), ("N.cs", "n")]);

        HandMadeTextButtonScan.Stale(counts, HandMadeTextButtonScan.Tally([("A.cs", "x")])).ShouldBeEmpty();
    }

    [Fact]
    public void SourceFilesSkipsBinAndObjAndThrowsOnAMissingProject()
    {
        var root = Path.Combine(Path.GetTempPath(), "dirlib-scan-" + Guid.NewGuid().ToString("N"));
        try
        {
            Write(root, "Ui", "A.cs");
            Write(root, Path.Combine("Ui", "Sub"), "B.cs");
            Write(root, Path.Combine("Ui", "bin", "Debug"), "Skip1.cs");
            Write(root, Path.Combine("Ui", "obj"), "Skip2.cs");
            Write(root, "Other", "C.cs");

            HandMadeTextButtonScan.SourceFiles(root, ["Ui", "Other"])
                .Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)
                .ShouldBe(["A.cs", "B.cs", "C.cs"]);

            var counts = HandMadeTextButtonScan.CountSites(HandMadeTextButtonScan.SourceFiles(root, ["Ui"]));
            counts.ShouldBe(new System.Collections.Generic.Dictionary<string, int> { ["A.cs|\"go\""] = 1 });

            var thrown = Should.Throw<DirectoryNotFoundException>(() => HandMadeTextButtonScan.SourceFiles(root, ["Ui", "Gone"]).ToList());
            thrown.Message.ShouldContain("Gone");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void Write(string root, string folder, string name)
    {
        var dir = Path.Combine(root, folder);
        Directory.CreateDirectory(dir);
        var body = name == "A.cs"
            ? "var n = Layout.Builder.Text(\"Go\", 12f, c).Clickable(new HitResult.ButtonHit(\"go\"), _ => Go());"
            : "class X { }";
        File.WriteAllText(Path.Combine(dir, name), body);
    }
}
