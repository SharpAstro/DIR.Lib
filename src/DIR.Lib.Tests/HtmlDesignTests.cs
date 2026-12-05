using System.Text.Json.Nodes;
using DIR.Lib.Html;
using DIR.Lib.Prototyping;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>
/// Two real designs (DSN-1 v2 and DSN-5 v1, copied unchanged from the designs folder) written in HTML: each loads from the
/// HTML and from the JSON with no problem, and every screen renders pixel for pixel the same from both, in a dark and a
/// light palette, and is not one flat colour. A difference is a translator form to fix, never an edit to the copied JSON. Each HTML carries <c>* { box-sizing: border-box; }</c> (#378): the JSON is the original design, whose sizes include their padding, and a browser's default would add it.
/// </summary>
public sealed class HtmlDesignTests
{
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");
    private static readonly string BoldFontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans-Bold.ttf");
    private static readonly string MonoFontPath = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSansMono.ttf");
    private static readonly PrototypeFaces Faces = new() { Regular = FontPath, Bold = BoldFontPath, Mono = MonoFontPath };
    private static readonly string DesignDir = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Html", "Designs");

    private static readonly UiTheme LightTheme = new()
    {
        Palette = NotificationsRenderTests.Light,
        Metrics = Prototype.DefaultTheme.Metrics,
    };

    public static TheoryData<string> Designs => ["dsn1-v2", "dsn5-v1"];

    public static TheoryData<string, string> DesignAndPalette => new()
    {
        { "dsn1-v2", "dark" }, { "dsn1-v2", "light" },
        { "dsn5-v1", "dark" }, { "dsn5-v1", "light" },
    };

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([DesignDir, .. parts]));

    private static UiTheme Theme(string palette) => palette == "dark" ? Prototype.DefaultTheme : LightTheme;

    /// <summary>The HTML side: DSN-1 is one section translated whole; DSN-5 is a header and one file per screen, each
    /// translated with TranslateScreen and placed under the header the way pilot keeps it.</summary>
    private static string AssembledFromHtml(string design)
    {
        if (design == "dsn1-v2")
        {
            var t = HtmlPrototype.Translate(Read("dsn1-v2.html"));
            t.Problems.ShouldBeEmpty(string.Join("; ", t.Problems.Select(p => p.ToString())));
            return t.Json!;
        }

        return Assemble(design, id =>
        {
            var t = HtmlPrototype.TranslateScreen(Read(design, id + ".html"), id);
            t.Problems.ShouldBeEmpty(string.Join("; ", t.Problems.Select(p => p.ToString())));
            return t.Json!;
        });
    }

    private static string AssembledFromJson(string design)
        => design == "dsn1-v2" ? Read("dsn1-v2.json") : Assemble(design, id => Read(design, id + ".json"));

    private static string Assemble(string design, Func<string, string> screen)
    {
        var header = JsonNode.Parse(Read(design, "prototype.json"))!.AsObject();
        var screens = new JsonArray();
        foreach (var id in new[] { "grid", "home" })
        {
            screens.Add(JsonNode.Parse(screen(id)));
        }

        header["screens"] = screens;
        return header.ToJsonString();
    }

    private static PrototypeDocument Load(string json)
    {
        var result = Prototype.Load(json);
        result.Problems.ShouldBeEmpty(string.Join("; ", result.Problems));
        return result.Document!;
    }

    [Theory]
    [MemberData(nameof(Designs))]
    public void TheHtmlLoadsWithNoProblems(string design)
        => Load(AssembledFromHtml(design)).Screens.Length.ShouldBeGreaterThan(0);

    [Theory]
    [MemberData(nameof(Designs))]
    public void TheCopiedJsonLoadsWithNoProblems(string design)
        => Load(AssembledFromJson(design)).Screens.Select(s => s.Id)
            .ShouldBe(Load(AssembledFromHtml(design)).Screens.Select(s => s.Id));

    /// <summary>What a render cannot show: every action, double action, tooltip, bind, condition and option list,
    /// with the JSON path of the node that carries it, in document order.</summary>
    private static List<string> Behaviour(string json)
    {
        var names = new[] { "action", "doubleAction", "tooltip", "bind", "when", "selectedWhen", "options" };
        var found = new List<string>();
        Walk(JsonNode.Parse(json)!, "$");
        return found;

        void Walk(JsonNode? node, string path)
        {
            if (node is JsonObject obj)
            {
                foreach (var name in names)
                {
                    if (obj[name] is { } value)
                    {
                        found.Add(path + "." + name + "=" + value.ToJsonString());
                    }
                }

                foreach (var (key, child) in obj)
                {
                    if (child is JsonObject or JsonArray)
                    {
                        Walk(child, path + "." + key);
                    }
                }
            }
            else if (node is JsonArray arr)
            {
                for (var i = 0; i < arr.Count; i++)
                {
                    Walk(arr[i], path + "[" + i + "]");
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Designs))]
    public void TheHtmlCarriesTheSameActionsTooltipsAndBindsAsTheJson(string design)
    {
        var fromJson = Behaviour(AssembledFromJson(design));

        fromJson.ShouldNotBeEmpty();
        Behaviour(AssembledFromHtml(design)).ShouldBe(fromJson);
    }

    [Theory]
    [MemberData(nameof(DesignAndPalette))]
    public void EachScreenRendersTheSamePixelsFromHtmlAndJson(string design, string palette)
    {
        var fromHtml = Prototype.Render(Load(AssembledFromHtml(design)), Faces, Theme(palette));
        var fromJson = Prototype.Render(Load(AssembledFromJson(design)), Faces, Theme(palette));

        fromHtml.Length.ShouldBeGreaterThan(0);
        fromJson.Select(r => r.Screen).ShouldBe(fromHtml.Select(r => r.Screen));
        for (var i = 0; i < fromHtml.Length; i++)
        {
            fromJson[i].Image.Pixels.AsSpan().SequenceEqual(fromHtml[i].Image.Pixels)
                .ShouldBeTrue($"{design}/{fromHtml[i].Screen} in {palette}: the HTML differs from the JSON");
        }
    }

    [Theory]
    [MemberData(nameof(DesignAndPalette))]
    public void NoScreenIsOneFlatColour(string design, string palette)
    {
        foreach (var (_, screen, image) in Prototype.Render(Load(AssembledFromHtml(design)), Faces, Theme(palette)))
        {
            var px = image.Pixels;
            var distinct = new HashSet<uint>();
            for (var i = 0; i + 3 < px.Length && distinct.Count < 8; i += 4)
            {
                distinct.Add(BitConverter.ToUInt32(px, i));
            }

            distinct.Count.ShouldBeGreaterThanOrEqualTo(8, $"{design}/{screen} in {palette} renders as (nearly) one colour");
        }
    }
}
