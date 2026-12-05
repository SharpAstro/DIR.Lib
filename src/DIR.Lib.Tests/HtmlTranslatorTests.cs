using System.Text.Json;
using DIR.Lib.Html;
using DIR.Lib.Prototyping;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>HtmlPrototype.Translate: each mapping of the first HTML subset, with the JSON loaded through Prototype.Load.</summary>
public sealed class HtmlTranslatorTests
{
    private const string Body = "<body style=\"width:360px;height:640px\">";

    private static JsonElement Translate(string html, Func<string, string?>? sheet = null)
    {
        var t = HtmlPrototype.Translate(html, sheet);
        t.Problems.ShouldBeEmpty(string.Join("; ", t.Problems.Select(p => p.ToString())));
        t.Json.ShouldNotBeNull();
        var load = Prototype.Load(t.Json!);
        load.Problems.ShouldBeEmpty(string.Join("; ", load.Problems.Select(p => p.Path + " " + p.Message)));
        return JsonDocument.Parse(t.Json!).RootElement.Clone();
    }

    private static JsonElement Root(JsonElement doc, int screen = 0) => doc.GetProperty("screens")[screen].GetProperty("root");

    private static JsonElement Child(JsonElement n, int i) => n.GetProperty("children")[i];

    private static string Str(JsonElement n, string name) => n.GetProperty(name).GetString()!;

    [Fact]
    public void Body_SizeIsTheDocumentAndOneScreenMain()
    {
        var doc = Translate("<html><head><title>t</title></head>" + Body + "<p>Hi</p></body></html>");

        doc.GetProperty("width").GetDouble().ShouldBe(360);
        doc.GetProperty("height").GetDouble().ShouldBe(640);
        Str(doc, "entry").ShouldBe("main");
        doc.GetProperty("screens").GetArrayLength().ShouldBe(1);
        Str(Root(doc), "kind").ShouldBe("vstack");
        Root(doc).TryGetProperty("width", out _).ShouldBeFalse();
        Str(Child(Root(doc), 0), "text").ShouldBe("Hi");
    }

    [Fact]
    public void Sections_AreScreensAndTheFirstIsTheEntry()
    {
        var doc = Translate(Body + "<section data-screen=\"Home page\" id=\"home\"><a href=\"#two\">Next</a></section>"
            + "<section data-screen id=\"two\"><p>Two</p></section></body>");

        Str(doc, "entry").ShouldBe("home");
        var screens = doc.GetProperty("screens");
        screens.GetArrayLength().ShouldBe(2);
        Str(screens[0], "title").ShouldBe("Home page");
        Str(screens[1], "title").ShouldBe("two");
        Str(Root(doc, 1), "kind").ShouldBe("vstack");
    }

    [Fact]
    public void Block_IsVStack_FlexRowIsHStack_FlexColumnIsVStack()
    {
        var doc = Translate(Body + "<div><div style=\"display:flex\"><p>a</p></div><div style=\"display:flex;flex-direction:column\"><p>b</p></div></div></body>");

        var outer = Child(Root(doc), 0);
        Str(outer, "kind").ShouldBe("vstack");
        Str(Child(outer, 0), "kind").ShouldBe("hstack");
        Str(Child(outer, 1), "kind").ShouldBe("vstack");
    }

    [Theory]
    [InlineData("header")]
    [InlineData("footer")]
    [InlineData("nav")]
    [InlineData("main")]
    [InlineData("section")]
    public void ContainerElements_AreStacks(string tag)
    {
        var doc = Translate(Body + "<" + tag + "><p>x</p></" + tag + "></body>");

        Str(Child(Root(doc), 0), "kind").ShouldBe("vstack");
    }

    [Fact]
    public void Text_CollapsesWhitespaceAndDecodesEntities()
    {
        var doc = Translate(Body + "<p>  Hello\n   <!-- c -->  world &amp; &lt;you&gt;  </p><span>a</span></body>");

        Str(Child(Root(doc), 0), "text").ShouldBe("Hello world & <you>");
        Str(Child(Root(doc), 1), "kind").ShouldBe("text");
    }

    [Fact]
    public void Headings_AreBoldWithSizes_AndCssOverrides()
    {
        var doc = Translate(Body + "<h1>A</h1><h2>B</h2><h3 style=\"font-size:30px;font-weight:normal\">C</h3></body>");

        var h1 = Child(Root(doc), 0);
        Str(h1, "weight").ShouldBe("bold");
        h1.GetProperty("fontSize").GetDouble().ShouldBe(28);
        Child(Root(doc), 1).GetProperty("fontSize").GetDouble().ShouldBe(22);
        var h3 = Child(Root(doc), 2);
        h3.GetProperty("fontSize").GetDouble().ShouldBe(30);
        Str(h3, "weight").ShouldBe("regular");
    }

    [Fact]
    public void TextProperties_AreEmittedAndInheritedFromContainers()
    {
        var doc = Translate(Body + "<div style=\"color:var(--Accent);font-size:16px;font-family:monospace;text-align:right\"><p style=\"font-weight:700\">x</p></div></body>");

        var p = Child(Child(Root(doc), 0), 0);
        Str(p, "color").ShouldBe("Accent");
        p.GetProperty("fontSize").GetDouble().ShouldBe(16);
        Str(p, "face").ShouldBe("mono");
        Str(p, "align").ShouldBe("far");
        Str(p, "weight").ShouldBe("bold");
        Child(Root(doc), 0).TryGetProperty("color", out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("left", "near")]
    [InlineData("start", "near")]
    [InlineData("center", "center")]
    [InlineData("end", "far")]
    public void TextAlign_Maps(string css, string expected)
    {
        var doc = Translate(Body + "<p style=\"text-align:" + css + "\">x</p></body>");

        Str(Child(Root(doc), 0), "align").ShouldBe(expected);
    }

    [Fact]
    public void Button_IdIsTheCall_OnclickNamesAnother()
    {
        var doc = Translate(Body + "<button id=\"save\">Save</button><button id=\"b\" onclick=\"other\">Go</button><button>Plain</button></body>");

        var save = Child(Root(doc), 0);
        Str(save, "kind").ShouldBe("button");
        Str(save, "text").ShouldBe("Save");
        Str(save, "id").ShouldBe("save");
        Str(save, "action").ShouldBe("call:save");
        Str(Child(Root(doc), 1), "action").ShouldBe("call:other");
        Child(Root(doc), 2).TryGetProperty("action", out _).ShouldBeFalse();
    }

    [Fact]
    public void Link_IsAButtonStyleLinkWithGoto()
    {
        var doc = Translate(Body + "<section data-screen id=\"a\"><a href=\"#b\">To b</a></section><section data-screen id=\"b\"><p>b</p></section></body>");

        var a = Child(Root(doc), 0);
        Str(a, "kind").ShouldBe("button");
        Str(a, "style").ShouldBe("link");
        Str(a, "action").ShouldBe("goto:b");
    }

    [Fact]
    public void Image_TakesSourceSizeAndAltAsTooltip()
    {
        var doc = Translate(Body + "<img src=\"art/cat.svg\" width=\"96\" height=\"64px\" alt=\"A cat\"></body>");

        var img = Child(Root(doc), 0);
        Str(img, "kind").ShouldBe("image");
        Str(img, "source").ShouldBe("art/cat.svg");
        img.GetProperty("width").GetDouble().ShouldBe(96);
        img.GetProperty("height").GetDouble().ShouldBe(64);
        Str(img, "tooltip").ShouldBe("A cat");
    }

    [Fact]
    public void Checkbox_LabelFromWrappingLabelOrLabelFor()
    {
        var doc = Translate(Body + "<label><input type=\"checkbox\" name=\"dark\"> Dark mode</label>"
            + "<input type=\"checkbox\" id=\"c2\" name=\"sound\"><label for=\"c2\">Sound</label></body>");

        var root = Root(doc);
        root.GetProperty("children").GetArrayLength().ShouldBe(2);
        Str(Child(root, 0), "kind").ShouldBe("checkbox");
        Str(Child(root, 0), "label").ShouldBe("Dark mode");
        Str(Child(root, 0), "bind").ShouldBe("dark");
        Str(Child(root, 1), "label").ShouldBe("Sound");
        Str(Child(root, 1), "bind").ShouldBe("sound");
        Str(Child(root, 1), "id").ShouldBe("c2");
    }

    [Fact]
    public void TextInput_TakesNameAndPlaceholder()
    {
        var doc = Translate(Body + "<input type=\"text\" name=\"email\" placeholder=\"you@example.com\"></body>");

        var input = Child(Root(doc), 0);
        Str(input, "kind").ShouldBe("textInput");
        Str(input, "bind").ShouldBe("email");
        Str(input, "placeholder").ShouldBe("you@example.com");
    }

    [Fact]
    public void Flex_GapGrowJustifyAlign()
    {
        var doc = Translate(Body + "<div style=\"display:flex;gap:8px;justify-content:space-between;align-items:flex-end\">"
            + "<span style=\"flex-grow:2\">a</span><span>b</span></div>"
            + "<div style=\"display:flex;flex-direction:column;justify-content:center;align-items:start\"><p style=\"flex-grow:1\">c</p></div></body>");

        var row = Child(Root(doc), 0);
        Str(row, "kind").ShouldBe("hstack");
        row.GetProperty("gap").GetDouble().ShouldBe(8);
        Str(row, "justify").ShouldBe("spaceBetween");
        Str(row, "align").ShouldBe("end");
        Str(Child(row, 0), "width").ShouldBe("star:2");
        var col = Child(Root(doc), 1);
        Str(col, "justify").ShouldBe("center");
        Str(col, "align").ShouldBe("start");
        Str(Child(col, 0), "height").ShouldBe("star:1");
    }

    [Fact]
    public void FlexUndeclared_EmitsNoAlignOrJustify()
    {
        var doc = Translate(Body + "<div style=\"display:flex\"><p>a</p></div></body>");

        var row = Child(Root(doc), 0);
        row.TryGetProperty("align", out _).ShouldBeFalse();
        row.TryGetProperty("justify", out _).ShouldBeFalse();
    }

    [Fact]
    public void WidthHeight_PxAndAuto()
    {
        var doc = Translate(Body + "<div style=\"width:120px;height:auto\"><p>x</p></div></body>");

        var d = Child(Root(doc), 0);
        d.GetProperty("width").GetDouble().ShouldBe(120);
        Str(d, "height").ShouldBe("auto");
    }

    [Theory]
    [InlineData("padding:8px", 8, -1)]
    [InlineData("padding:4px 12px", 12, 4)]
    [InlineData("padding:6px 6px", 6, -1)]
    [InlineData("padding:4px 12px 4px", 12, 4)]
    [InlineData("padding:4px 12px 4px 12px", 12, 4)]
    public void Padding_OneOrTwoValues(string css, double padding, int paddingY)
    {
        var doc = Translate(Body + "<div style=\"" + css + "\"><p>x</p></div></body>");

        var d = Child(Root(doc), 0);
        d.GetProperty("padding").GetDouble().ShouldBe(padding);
        if (paddingY >= 0)
        {
            d.GetProperty("paddingY").GetDouble().ShouldBe(paddingY);
        }
        else
        {
            d.TryGetProperty("paddingY", out _).ShouldBeFalse();
        }
    }

    [Fact]
    public void Box_BackgroundBorderRadiusAndHover()
    {
        var doc = Translate(Body + "<style>.card:hover { background-color: rgb(10, 20, 30) }</style>"
            + "<div class=\"card\" style=\"background:#fff;border:2px solid var(--Accent);border-radius:6px\"><p>x</p></div>"
            + "<div style=\"background-color:red;border-width:3px;border-color:#00f;border-style:solid\"><p>y</p></div></body>");

        var card = Child(Root(doc), 0);
        Str(card, "background").ShouldBe("#ffffff");
        Str(card, "border").ShouldBe("Accent");
        card.GetProperty("borderWidth").GetDouble().ShouldBe(2);
        card.GetProperty("borderRadius").GetDouble().ShouldBe(6);
        Str(card, "hoverBackground").ShouldBe("#0a141e");
        var second = Child(Root(doc), 1);
        Str(second, "background").ShouldBe("#ff0000");
        Str(second, "border").ShouldBe("#0000ff");
        second.GetProperty("borderWidth").GetDouble().ShouldBe(3);
    }

    [Fact]
    public void LinkedStylesheet_GoesThroughTheCallback()
    {
        var doc = Translate("<html><head><link rel=\"stylesheet\" href=\"a.css\"></head>" + Body + "<p class=\"x\">x</p></body></html>",
            href => href == "a.css" ? ".x { color: red }" : null);

        Str(Child(Root(doc), 0), "color").ShouldBe("#ff0000");
    }

    [Fact]
    public void Ids_AreEmittedOnAnyElement()
    {
        var doc = Translate(Body + "<div id=\"box-1\"><p id=\"t_2\">x</p></div></body>");

        Str(Child(Root(doc), 0), "id").ShouldBe("box-1");
        Str(Child(Child(Root(doc), 0), 0), "id").ShouldBe("t_2");
    }

    [Fact]
    public void JsonStrings_AreEscaped()
    {
        var doc = Translate(Body + "<p>a &quot;q&quot; \\ b</p></body>");

        Str(Child(Root(doc), 0), "text").ShouldBe("a \"q\" \\ b");
    }

    [Fact]
    public void SourceMap_PathsAnswerByLongestPrefix()
    {
        var html = Body + "\n<div style=\"padding:4px\">\n<button id=\"go\">Go</button></div></body>";
        var t = HtmlPrototype.Translate(html);

        t.Problems.ShouldBeEmpty();
        t.TryGetSource("$.screens[0].root.children[0]", out var div).ShouldBeTrue();
        div.Line.ShouldBe(2);
        div.Column.ShouldBe(1);
        t.TryGetSource("$.screens[0].root.children[0].padding", out var pad).ShouldBeTrue();
        pad.Line.ShouldBe(2);
        pad.Column.ShouldBe(13);
        t.TryGetSource("$.screens[0].root.children[0].children[0].action", out var action).ShouldBeTrue();
        action.Line.ShouldBe(3);
        action.Column.ShouldBe(9);
        t.TryGetSource("$.screens[0].root.children[0].children[0].noSuchProperty", out var button).ShouldBeTrue();
        button.Line.ShouldBe(3);
        button.Column.ShouldBe(1);
        t.TryGetSource("$.width", out var w).ShouldBeTrue();
        w.Line.ShouldBe(1);
        t.TryGetSource("nonsense", out _).ShouldBeFalse();
    }

    [Fact]
    public void SourceMap_CoversEveryPathTheLoaderMayReport()
    {
        var t = HtmlPrototype.Translate(Body + "<div><p>x</p><button id=\"b\">y</button></div></body>");

        var doc = JsonDocument.Parse(t.Json!).RootElement;
        void Walk(JsonElement n, string path)
        {
            t.TryGetSource(path, out _).ShouldBeTrue(path);
            foreach (var p in n.EnumerateObject())
            {
                t.TryGetSource(path + "." + p.Name, out _).ShouldBeTrue(path + "." + p.Name);
            }

            if (n.TryGetProperty("children", out var kids))
            {
                for (var i = 0; i < kids.GetArrayLength(); i++)
                {
                    Walk(kids[i], path + ".children[" + i + "]");
                }
            }
        }

        Walk(Root(doc), "$.screens[0].root");
    }

    // The hand-kept tables of what the translator can emit are held to the format's own vocabulary.

    [Fact]
    [Trait("Category", "Invariant")]
    public void EmittedKindsAndProperties_AreInPrototypeVocabulary()
    {
        var common = PrototypeVocabulary.Common.Select(p => p.Name).Concat(new[] { "action", "when", "bind", "children" }).ToHashSet();
        foreach (var name in HtmlPrototype.CommonProperties)
        {
            common.ShouldContain(name);
        }

        foreach (var (kind, props) in HtmlPrototype.EmittedKinds)
        {
            PrototypeVocabulary.Kinds.ShouldContainKey(kind);
            var own = PrototypeVocabulary.Kinds[kind].Properties.Select(p => p.Name).ToHashSet();
            foreach (var p in props)
            {
                own.ShouldContain(p, kind + "." + p);
            }
        }
    }

    [Fact]
    [Trait("Category", "Invariant")]
    public void ColorRoles_EqualPrototypeVocabulary()
    {
        HtmlPrototype.ColorRoles.ShouldBe(PrototypeVocabulary.ColorRoles.ToArray());
    }

    [Fact]
    public void EverythingEmittedByARichDocument_IsInTheTables()
    {
        var t = Translate(Body + "<style>.k:hover { background-color: #123 }</style>"
            + "<div class=\"k\" style=\"display:flex;gap:2px;justify-content:center;align-items:center;padding:1px 2px;background:red;border:1px solid #000;border-radius:3px;width:50px;height:20px\">"
            + "<h1 style=\"color:blue;font-family:monospace;text-align:center\">t</h1><button id=\"x\">b</button><a href=\"#main\">l</a><img src=\"a.png\" alt=\"i\">"
            + "<label><input type=\"checkbox\" name=\"c\"> L</label><input type=\"text\" name=\"n\" placeholder=\"p\" style=\"font-size:12px\"></div></body>");

        var commonAll = HtmlPrototype.CommonProperties.ToHashSet();
        void Walk(JsonElement n)
        {
            var kind = Str(n, "kind");
            HtmlPrototype.EmittedKinds.ShouldContainKey(kind);
            foreach (var p in n.EnumerateObject().Where(p => p.Name != "kind"))
            {
                (commonAll.Contains(p.Name) || HtmlPrototype.EmittedKinds[kind].Contains(p.Name)).ShouldBeTrue(kind + "." + p.Name);
            }

            if (n.TryGetProperty("children", out var kids))
            {
                foreach (var c in kids.EnumerateArray())
                {
                    Walk(c);
                }
            }
        }

        Walk(Root(t));
    }

    // ---------- containers (#374) ----------

    [Theory]
    [InlineData("repeat(3, 1fr)", 3)]
    [InlineData("repeat(1, 1fr)", 1)]
    [InlineData("1fr 1fr", 2)]
    [InlineData("1fr", 1)]
    [InlineData("1fr 1fr 1fr 1fr", 4)]
    public void Grid_NEqualColumns(string template, int columns)
    {
        var doc = Translate(Body + "<div style=\"display:grid;grid-template-columns:" + template + ";gap:5px\"><p>a</p><p>b</p></div></body>");

        var grid = Child(Root(doc), 0);
        Str(grid, "kind").ShouldBe("grid");
        grid.GetProperty("columns").GetInt32().ShouldBe(columns);
        grid.GetProperty("gap").GetDouble().ShouldBe(5);
        grid.GetProperty("children").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public void Wrap_RowByDefaultAndColumnWhenVertical()
    {
        var doc = Translate(Body + "<div style=\"display:flex;flex-wrap:wrap;gap:4px\"><p>a</p></div>"
            + "<div style=\"display:flex;flex-wrap:wrap;flex-direction:column;gap:2px;height:50px\"><p>b</p></div>"
            + "<div style=\"display:flex;flex-wrap:nowrap\"><p>c</p></div></body>");

        var row = Child(Root(doc), 0);
        Str(row, "kind").ShouldBe("wrap");
        row.GetProperty("gap").GetDouble().ShouldBe(4);
        row.TryGetProperty("vertical", out _).ShouldBeFalse();
        var column = Child(Root(doc), 1);
        Str(column, "kind").ShouldBe("wrap");
        column.GetProperty("vertical").GetBoolean().ShouldBeTrue();
        column.GetProperty("height").GetDouble().ShouldBe(50);
        Str(Child(Root(doc), 2), "kind").ShouldBe("hstack");
    }

    [Fact]
    public void Dock_SidesTakeTheirExtentAsSize()
    {
        var doc = Translate(Body + "<div data-dock><div data-side=\"top\" style=\"height:30px;width:100%\"><p>t</p></div>"
            + "<div data-side=\"left\" style=\"width:80px\"><p>l</p></div><div data-side=\"right\" style=\"width:20px;height:10px\"><p>r</p></div>"
            + "<div data-side=\"bottom\" style=\"height:12px\"><p>b</p></div><div><p>fill</p></div></div></body>");

        var dock = Child(Root(doc), 0);
        Str(dock, "kind").ShouldBe("dock");
        var top = Child(dock, 0);
        Str(top, "side").ShouldBe("top");
        top.GetProperty("size").GetDouble().ShouldBe(30);
        top.TryGetProperty("height", out _).ShouldBeFalse();
        Str(top, "width").ShouldBe("star");
        var left = Child(dock, 1);
        Str(left, "side").ShouldBe("left");
        left.GetProperty("size").GetDouble().ShouldBe(80);
        left.TryGetProperty("width", out _).ShouldBeFalse();
        var right = Child(dock, 2);
        right.GetProperty("size").GetDouble().ShouldBe(20);
        right.GetProperty("height").GetDouble().ShouldBe(10);
        Child(dock, 3).GetProperty("size").GetDouble().ShouldBe(12);
        Child(dock, 4).TryGetProperty("side", out _).ShouldBeFalse();
    }

    [Fact]
    public void Overlay_FirstChildTheLayerSecondOnTop()
    {
        var doc = Translate(Body + "<div style=\"position:relative;width:100%\"><div><p>layer</p></div>"
            + "<div style=\"position:absolute;inset:0\"><p>over</p></div></div></body>");

        var overlay = Child(Root(doc), 0);
        Str(overlay, "kind").ShouldBe("overlay");
        Str(overlay, "width").ShouldBe("star");
        overlay.TryGetProperty("position", out _).ShouldBeFalse();
        overlay.GetProperty("children").GetArrayLength().ShouldBe(2);
        Str(Child(Child(overlay, 0), 0), "text").ShouldBe("layer");
        Child(overlay, 1).TryGetProperty("inset", out _).ShouldBeFalse();
        Str(Child(Child(overlay, 1), 0), "text").ShouldBe("over");
    }

    [Fact]
    public void Overlay_InsetZeroInPxIsAccepted()
    {
        var doc = Translate(Body + "<div style=\"position:relative\"><p>a</p><p style=\"position:absolute;inset:0px\">b</p></div></body>");

        Str(Child(Root(doc), 0), "kind").ShouldBe("overlay");
    }

    [Fact]
    public void Modal_OpenAttributeAndDismissAction()
    {
        var doc = Translate("<body style=\"width:360px;height:640px\"><section data-screen id=\"a\"><div><p>page</p>"
            + "<dialog open data-dismiss=\"goto:b\" style=\"width:100px;height:50px\"><p>card</p></dialog></div></section>"
            + "<section data-screen id=\"b\"><div><p>page</p><dialog><p>card</p></dialog></div><a href=\"#a\">back</a></section></body>");

        var open = Child(Root(doc), 0);
        Str(open, "kind").ShouldBe("modal");
        open.GetProperty("open").GetBoolean().ShouldBeTrue();
        Str(open, "action").ShouldBe("goto:b");
        Str(Child(open, 0), "kind").ShouldBe("text");
        Child(open, 1).GetProperty("width").GetDouble().ShouldBe(100);
        var closed = Child(Root(doc, 1), 0);
        Str(closed, "kind").ShouldBe("modal");
        closed.GetProperty("open").GetBoolean().ShouldBeFalse();
        closed.TryGetProperty("action", out _).ShouldBeFalse();
    }

    /// <summary>The 1-based column where <paramref name="needle"/> first sits in <paramref name="line"/>.</summary>
    private static int Col(string line, string needle)
    {
        var i = line.IndexOf(needle, StringComparison.Ordinal);
        i.ShouldBeGreaterThanOrEqualTo(0, needle);
        return i + 1;
    }

    [Fact]
    public void Containers_DismissGotoCountsAsALink()
    {
        var html = ("<body style=\"width:360px;height:640px\"><section data-screen id=\"a\"><div><p>page</p>"
            + "<dialog open data-dismiss=\"goto:nowhere\"><p>card</p></dialog></div></section></body>");
        var t = HtmlPrototype.Translate(html);

        t.Json.ShouldBeNull();
        t.Problems.ShouldContain(p => p.Subject == "data-dismiss" && p.Line == 1 && p.Column == Col(html, "data-dismiss"), string.Join("; ", t.Problems));
    }

    private static HtmlTranslation Names(string html)
    {
        var t = HtmlPrototype.Translate(html);
        t.Problems.ShouldBeEmpty(string.Join("; ", t.Problems.Select(p => p.ToString())));
        return t;
    }

    [Fact]
    public void Names_ScreensInDocumentOrderEntryFirst()
    {
        var t = Names(Body + "\n<section data-screen id=\"home\"><a href=\"#two\">x</a></section>\n<section data-screen id=\"two\"><p>2</p></section></body>");

        t.Screens.Select(s => s.Id).ShouldBe(["home", "two"]);
        t.Screens[0].Position.Line.ShouldBe(2);
        t.Screens[1].Position.Line.ShouldBe(3);
    }

    [Fact]
    public void Names_ABodyWithNoSectionsIsMain()
    {
        Names(Body + "<p>x</p></body>").Screens.Select(s => s.Id).ShouldBe(["main"]);
    }

    [Fact]
    public void Names_CallsFromOnclickAndIdAtTheirFirstUse()
    {
        var t = Names(Body + "\n<button id=\"save\">S</button>\n<button onclick=\"other\">O</button>\n<button id=\"b\" onclick=\"save\">again</button><button>plain</button></body>");

        t.Calls.Select(c => c.Name).ShouldBe(["save", "other"]);
        t.Calls[0].Position.Line.ShouldBe(2);
        t.Calls[1].Position.Line.ShouldBe(3);
    }

    [Fact]
    public void Names_BindsKeepKindAndAreDistinctPerNameAndKind()
    {
        var t = Names(Body + "\n<label><input type=\"checkbox\" name=\"dark\"> Dark</label>\n<input type=\"text\" name=\"email\">\n<input type=\"text\" name=\"dark\"><input type=\"text\" name=\"email\"></body>");

        t.Binds.Select(b => (b.Name, b.Kind)).ShouldBe(
            [("dark", HtmlBindKind.Checkbox), ("email", HtmlBindKind.Text), ("dark", HtmlBindKind.Text)]);
        t.Binds[0].Position.Line.ShouldBe(2);
        t.Binds[1].Position.Line.ShouldBe(3);
    }

    [Fact]
    public void Problem_ALinkToNoScreenIsReportedAtTheHref()
    {
        var t = HtmlPrototype.Translate(Body + "\n<section data-screen id=\"a\">\n<a href=\"#gone\">x</a></section></body>");

        t.Json.ShouldBeNull();
        var p = t.Problems.ShouldHaveSingleItem();
        p.Message.ShouldContain("gone");
        p.Line.ShouldBe(3);
        p.Column.ShouldBe(Col("<a href=\"#gone\">x</a></section></body>", "href"));
    }

    [Fact]
    public void Problem_ADuplicateScreenIdIsReportedAtTheSecondSection()
    {
        var t = HtmlPrototype.Translate(Body + "\n<section data-screen id=\"a\"><p>1</p></section>\n<section data-screen id=\"a\"><p>2</p></section></body>");

        var p = t.Problems.ShouldHaveSingleItem();
        p.Message.ShouldContain("duplicate screen id 'a'");
        p.Line.ShouldBe(3);
        p.Column.ShouldBe(Col("<section data-screen id=\"a\"><p>2</p></section></body>", "id="));
    }

    [Fact]
    public void Problem_AnIdUsedTwiceOnOneScreenIsReportedAtTheSecond()
    {
        var t = HtmlPrototype.Translate(Body + "\n<p id=\"x\">1</p>\n<p id=\"x\">2</p></body>");

        var p = t.Problems.ShouldHaveSingleItem();
        p.Message.ShouldContain("duplicate id 'x'");
        p.Line.ShouldBe(3);
        p.Column.ShouldBe(Col("<p id=\"x\">2</p></body>", "id="));
    }

    [Fact]
    public void Problem_TheSameIdOnTwoScreensIsFine_AndAnUnreachedScreenIsReported()
    {
        Names(Body + "<section data-screen id=\"a\"><p id=\"x\">1</p><a href=\"#b\">b</a></section><section data-screen id=\"b\"><p id=\"x\">2</p></section></body>");

        var t = HtmlPrototype.Translate(Body + "\n<section data-screen id=\"a\"><p>1</p></section>\n<section data-screen id=\"b\"><p>2</p></section></body>");
        var p = t.Problems.ShouldHaveSingleItem();
        p.Message.ShouldContain("screen 'b' cannot be reached");
        p.Line.ShouldBe(3);
        p.Column.ShouldBe(Col("<section data-screen id=\"b\"><p>2</p></section></body>", "id="));
    }

    [Fact]
    public void Problem_ABindToTheReadOnlyTargetStateIsReportedAtTheNameValue()
    {
        var t = HtmlPrototype.Translate(Body + "\n<input type=\"text\" name=\"target\"></body>");

        t.Json.ShouldBeNull();
        var p = t.Problems.ShouldHaveSingleItem();
        p.Message.ShouldContain("'target' is read-only");
        p.Line.ShouldBe(2);
        p.Column.ShouldBe(Col("<input type=\"text\" name=\"target\"></body>", "target\""));
    }

    private static string FixtureHtml(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Html", name + ".html"));

    [Fact]
    public void Names_FormFixture()
    {
        var t = HtmlPrototype.Translate(FixtureHtml("form"));
        t.Problems.ShouldBeEmpty();

        t.Screens.Select(s => s.Id).ShouldBe(["main"]);
        t.Calls.Select(c => c.Name).ShouldBe(["create_account"]);
        t.Calls[0].Position.Line.ShouldBe(12);
        t.Binds.Select(b => (b.Name, b.Kind)).ShouldBe(
            [("email", HtmlBindKind.Text), ("fullName", HtmlBindKind.Text), ("dark", HtmlBindKind.Checkbox), ("news", HtmlBindKind.Checkbox)]);
        t.Binds.Select(b => b.Position.Line).ShouldBe([7, 9, 10, 11]);
    }

    [Fact]
    public void Names_ScreensFixture()
    {
        var t = HtmlPrototype.Translate(FixtureHtml("screens"));
        t.Problems.ShouldBeEmpty();

        t.Screens.Select(s => s.Id).ShouldBe(["home", "about"]);
        t.Screens.Select(s => s.Position.Line).ShouldBe([5, 10]);
        t.Calls.ShouldBeEmpty();
        t.Binds.ShouldBeEmpty();
    }

    // ---------- leaves and global attributes (#374) ----------

    [Fact]
    [Trait("Category", "Invariant")]
    public void IconNames_EqualIconKind()
    {
        HtmlPrototype.IconNames.Order().ToArray().ShouldBe(Enum.GetNames<DIR.Lib.Layout.IconKind>().Order().ToArray());
    }

    [Fact]
    public void Leaf_EmptyDivIsASpacerAndWithABackgroundABox()
    {
        var doc = Translate(Body + "<div style=\"display:flex\"><div style=\"flex-grow:1\"></div><div style=\"width:10px;height:4px\"> </div>"
            + "<div style=\"width:6px;height:8px;background-color:#102030\"></div></div></body>");

        var row = Child(Root(doc), 0);
        Str(Child(row, 0), "kind").ShouldBe("spacer");
        Str(Child(row, 0), "width").ShouldBe("star:1");
        Str(Child(row, 1), "kind").ShouldBe("spacer");
        Child(row, 1).GetProperty("width").GetDouble().ShouldBe(10);
        var box = Child(row, 2);
        Str(box, "kind").ShouldBe("box");
        Str(box, "color").ShouldBe("#102030");
        box.TryGetProperty("background", out _).ShouldBeFalse();
        box.GetProperty("height").GetDouble().ShouldBe(8);
    }

    [Fact]
    public void Leaf_CanvasIsAFillWithItsSizeAsMinimums()
    {
        var doc = Translate(Body + "<canvas width=\"120\" height=\"80\"></canvas></body>");

        var fill = Child(Root(doc), 0);
        Str(fill, "kind").ShouldBe("fill");
        fill.GetProperty("minWidth").GetDouble().ShouldBe(120);
        fill.GetProperty("minHeight").GetDouble().ShouldBe(80);
    }

    [Fact]
    public void Leaf_IconTakesItsSizeAndColourDeclaredOrInherited()
    {
        var doc = Translate(Body + "<div style=\"color:var(--Accent);font-size:20px\"><i data-icon=\"Pin\"></i>"
            + "<i data-icon=\"Search\" style=\"font-size:12px;color:#ff0000\"></i></div></body>");

        var inherited = Child(Child(Root(doc), 0), 0);
        Str(inherited, "kind").ShouldBe("icon");
        Str(inherited, "icon").ShouldBe("Pin");
        inherited.GetProperty("iconSize").GetDouble().ShouldBe(20);
        Str(inherited, "color").ShouldBe("Accent");
        var own = Child(Child(Root(doc), 0), 1);
        own.GetProperty("iconSize").GetDouble().ShouldBe(12);
        Str(own, "color").ShouldBe("#ff0000");
    }

    [Fact]
    public void Leaf_PreMarkdownKeepsItsTextAsWrittenMinusOneLeadingNewline()
    {
        var doc = Translate(Body + "<pre data-markdown>\n# Title\n\n  - one\n  - two &amp; three\n</pre></body>");

        var md = Child(Root(doc), 0);
        Str(md, "kind").ShouldBe("markdown");
        Str(md, "source").ShouldBe("# Title\n\n  - one\n  - two & three\n");
    }

    [Fact]
    public void Globals_ActionsWhenAndTooltipLowerToTheirProperties()
    {
        var doc = Translate(Body + "<div data-when=\"mode=edit\" data-selected-when=\"target=compact\" title=\"The row\" data-action=\"toggle:open\" data-double-action=\"set:mode=view\"><p>x</p></div>"
            + "<button data-action=\"set:mode=edit\" id=\"save\">S</button><a data-action=\"call:help\">h</a></body>");

        var row = Child(Root(doc), 0);
        Str(row, "when").ShouldBe("mode=edit");
        Str(row, "selectedWhen").ShouldBe("target=compact");
        Str(row, "tooltip").ShouldBe("The row");
        Str(row, "action").ShouldBe("toggle:open");
        Str(row, "doubleAction").ShouldBe("set:mode=view");
        Str(Child(Root(doc), 1), "action").ShouldBe("set:mode=edit");
        Str(Child(Root(doc), 2), "action").ShouldBe("call:help");
    }

    [Fact]
    public void Globals_GotosAndCallsOfBothActionsAreNamed()
    {
        var t = Names(Body + "\n<section data-screen id=\"a\"><div data-action=\"goto:b\" data-double-action=\"call:twice\"><p>x</p></div></section>"
            + "<section data-screen id=\"b\"><p data-action=\"call:back\">y</p></section></body>");

        t.Screens.Select(s => s.Id).ShouldBe(["a", "b"]);
        t.Calls.Select(c => c.Name).ShouldBe(["twice", "back"]);
    }

    [Fact]
    public void Globals_ADoubleActionGotoReachesItsScreen()
    {
        Names(Body + "<section data-screen id=\"a\"><p data-double-action=\"goto:b\">x</p></section><section data-screen id=\"b\"><p>y</p></section></body>");
    }

    [Fact]
    public void Size_OneHundredPercentIsStarAcrossTheParentsAxis()
    {
        var doc = Translate(Body + "<div style=\"width:100%;height:100%\"><p>x</p></div>"
            + "<div style=\"display:flex;flex-direction:column\"><div style=\"width:100%;height:4px\"></div></div></body>");

        Str(Child(Root(doc), 0), "width").ShouldBe("star");
        Str(Child(Root(doc), 0), "height").ShouldBe("star");
        Str(Child(Child(Root(doc), 1), 0), "width").ShouldBe("star");
    }

    [Fact]
    public void Names_ToolbarFixture()
    {
        var t = HtmlPrototype.Translate(FixtureHtml("toolbar"), href => href == "toolbar.css" ? File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Html", "toolbar.css")) : null);
        t.Problems.ShouldBeEmpty();

        t.Screens.Select(s => s.Id).ShouldBe(["main"]);
        t.Calls.ShouldBeEmpty();
        t.Binds.ShouldBeEmpty();
    }

    // ---- controls (#374) ----

    private static HtmlBindKind[] BindKinds(string html) => Names(html).Binds.Select(b => b.Kind).ToArray();

    [Fact]
    public void Select_IsADropdownWithItsOptionTextsAndLabelAndAChoiceBind()
    {
        var html = Body + "<label for=\"f\">Flavor</label><select id=\"f\" name=\"flavor\"><option>Vanilla</option><option value=\"Dark choc\">Dark  choc</option></select></body>";
        var root = Root(Translate(html));
        var n = Child(root, 1);

        Str(n, "kind").ShouldBe("dropdown");
        Str(n, "bind").ShouldBe("flavor");
        n.TryGetProperty("label", out _).ShouldBeFalse();
        Str(n, "width").ShouldBe("auto");
        n.GetProperty("options").EnumerateArray().Select(o => o.GetString()).ShouldBe(["Vanilla", "Dark choc"]);
        // The label stays visible text where it is written.
        root.GetProperty("children").GetArrayLength().ShouldBe(2);
        Str(Child(root, 0), "kind").ShouldBe("text");
        Str(Child(root, 0), "text").ShouldBe("Flavor");
        BindKinds(html).ShouldBe([HtmlBindKind.Choice]);
    }

    [Fact]
    public void Range_IsASliderWithMinMaxColorAndANumberBind()
    {
        var html = Body + "<input type=\"range\" name=\"level\" min=\"-2\" max=\"10.5\" style=\"color:var(--Success)\"></body>";
        var n = Child(Root(Translate(html)), 0);

        Str(n, "kind").ShouldBe("slider");
        Str(n, "bind").ShouldBe("level");
        n.GetProperty("min").GetDouble().ShouldBe(-2);
        n.GetProperty("max").GetDouble().ShouldBe(10.5);
        n.GetProperty("value").GetDouble().ShouldBe(4.25, "no value is the midpoint");
        Str(n, "color").ShouldBe("Success");
        BindKinds(html).ShouldBe([HtmlBindKind.Number]);
    }

    [Fact]
    public void Range_WithNoBoundsTakesHtmlsDefaultsAndTheMidpoint()
    {
        var n = Child(Root(Translate(Body + "<input type=\"range\" name=\"v\"></body>")), 0);

        n.GetProperty("min").GetDouble().ShouldBe(0);
        n.GetProperty("max").GetDouble().ShouldBe(100);
        n.GetProperty("value").GetDouble().ShouldBe(50);
    }

    [Fact]
    public void Range_WithBoundsAndNoValueStartsAtTheMidpoint()
    {
        var n = Child(Root(Translate(Body + "<input type=\"range\" name=\"v\" min=\"0\" max=\"10\"></body>")), 0);

        n.GetProperty("value").GetDouble().ShouldBe(5);
    }

    [Fact]
    public void Range_AWrittenValueIsEmitted()
    {
        var n = Child(Root(Translate(Body + "<input type=\"range\" name=\"v\" min=\"0\" max=\"300\" value=\"120\"></body>")), 0);

        n.GetProperty("value").GetDouble().ShouldBe(120);
    }

    [Theory]
    [InlineData("value=\"101\"")]
    [InlineData("value=\"-1\"")]
    [InlineData("value=\"abc\"")]
    public void Problem_ARangeValueOutsideTheBoundsOrNotANumberIsReportedAtTheValue(string attr)
    {
        var html = Body + "\n<input type=\"range\" name=\"v\" " + attr + "></body>";
        var t = HtmlPrototype.Translate(html);

        t.Json.ShouldBeNull();
        var p = t.Problems.ShouldHaveSingleItem();
        p.Subject.ShouldBe("value");
        p.Line.ShouldBe(2);
    }

    [Fact]
    public void Progress_ValueIsValueOverMaxAndMaxDefaultsToOne()
    {
        var doc = Translate(Body + "<label for=\"p\">Load</label><progress id=\"p\" value=\"30\" max=\"120\" style=\"color:var(--Accent)\"></progress><progress value=\"0.25\"></progress></body>");
        Str(Child(Root(doc), 0), "text").ShouldBe("Load");
        var a = Child(Root(doc), 1);
        var b = Child(Root(doc), 2);

        Str(a, "kind").ShouldBe("progress");
        a.GetProperty("value").GetDouble().ShouldBe(0.25);
        a.TryGetProperty("label", out _).ShouldBeFalse();
        a.GetProperty("width").GetDouble().ShouldBe(160);
        Str(a, "color").ShouldBe("Accent");
        b.GetProperty("value").GetDouble().ShouldBe(0.25);
        b.TryGetProperty("label", out _).ShouldBeFalse();
    }

    [Fact]
    public void Progress_BackgroundColorIsItsTrackNotAGeneralBackground()
    {
        var n = Child(Root(Translate(Body + "<progress value=\"1\" style=\"background-color:var(--Separator)\"></progress></body>")), 0);

        Str(n, "track").ShouldBe("Separator");
        n.TryGetProperty("background", out _).ShouldBeFalse();
    }

    [Fact]
    public void Switch_IsACheckboxWithRoleSwitchWithAnOptionalLabelAndAFlagBind()
    {
        var html = Body + "<label><input type=\"checkbox\" role=\"switch\" name=\"a\"> Alpha</label><input type=\"checkbox\" role=\"switch\" name=\"b\">"
            + "<input type=\"checkbox\" role=\"switch\" id=\"c\" name=\"c\"><label for=\"c\">Gamma</label></body>";
        var root = Root(Translate(html));

        Str(Child(root, 0), "kind").ShouldBe("switch");
        Str(Child(root, 0), "label").ShouldBe("Alpha");
        Str(Child(root, 1), "kind").ShouldBe("switch");
        Child(root, 1).TryGetProperty("label", out _).ShouldBeFalse();
        Str(Child(root, 2), "label").ShouldBe("Gamma");
        root.GetProperty("children").GetArrayLength().ShouldBe(3);
        BindKinds(html).ShouldBe([HtmlBindKind.Switch, HtmlBindKind.Switch, HtmlBindKind.Switch]);
    }

    [Fact]
    public void RadioGroup_IsAButtonGroupWithTheLabelTextsAsOptionsAndOneChoiceBind()
    {
        var html = Body + "<div role=\"radiogroup\" style=\"width:100%;padding:4px\"><label><input type=\"radio\" name=\"size\" value=\"Small\"> Small</label>"
            + "<input type=\"radio\" id=\"m\" name=\"size\"><label for=\"m\">Medium</label><label><input type=\"radio\" name=\"size\"> Large</label></div></body>";
        var n = Child(Root(Translate(html)), 0);

        Str(n, "kind").ShouldBe("buttonGroup");
        Str(n, "bind").ShouldBe("size");
        n.GetProperty("options").EnumerateArray().Select(o => o.GetString()).ShouldBe(["Small", "Medium", "Large"]);
        Str(n, "width").ShouldBe("star");
        n.GetProperty("padding").GetDouble().ShouldBe(4);
        n.TryGetProperty("children", out _).ShouldBeFalse();
        BindKinds(html).ShouldBe([HtmlBindKind.Choice]);
    }

    [Fact]
    public void RadioGroup_WithDataStyleSegmentedIsASegmented()
    {
        var html = Body + "<div role=\"radiogroup\" data-style=\"segmented\"><label><input type=\"radio\" name=\"v\"> A</label><label><input type=\"radio\" name=\"v\"> B</label></div></body>";
        var n = Child(Root(Translate(html)), 0);

        Str(n, "kind").ShouldBe("segmented");
        Str(n, "bind").ShouldBe("v");
        n.GetProperty("options").GetArrayLength().ShouldBe(2);
        BindKinds(html).ShouldBe([HtmlBindKind.Choice]);
    }

    [Fact]
    public void RadioGroup_WithDataStyleTabsIsATabStrip()
    {
        var html = Body + "<div role=\"radiogroup\" data-style=\"tabs\"><label><input type=\"radio\" name=\"tab\"> Project</label><label><input type=\"radio\" name=\"tab\"> Frames</label></div></body>";
        var n = Child(Root(Translate(html)), 0);

        Str(n, "kind").ShouldBe("tabs");
        Str(n, "bind").ShouldBe("tab");
        n.GetProperty("options").EnumerateArray().Select(o => o.GetString()).ShouldBe(["Project", "Frames"]);
        BindKinds(html).ShouldBe([HtmlBindKind.Choice]);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("table, thead, tbody, tr, th, td")]
    public void Table_BorderBoxResetIsNoProblem(string selector)
    {
        var html = "<html><head><style>" + selector + " { box-sizing: border-box; }</style></head>" + Body
            + "<table><thead><tr><th style=\"width:100px\">A</th><th>B</th></tr></thead>"
            + "<tbody><tr><td>a</td><td>b</td></tr></tbody></table></body></html>";
        var t = Child(Root(Translate(html)), 0);

        Str(t, "kind").ShouldBe("table");
        t.GetProperty("columns").EnumerateArray().Select(o => o.GetString()).ShouldBe(["A", "B"]);
    }

    private const string Reset = "<html><head><style>* { box-sizing: border-box; padding: 0; color: var(--BodyText); }</style></head>";

    [Theory]
    [InlineData("<table><thead><tr><th style=\"width:100px\">A</th><th>B</th></tr></thead><tbody><tr><td>a</td><td>b</td></tr></tbody></table>")]
    [InlineData("<table><tr><th>A</th><th>B</th></tr><tr><td>a</td><td>b</td></tr></table>")]
    [InlineData("<div role=\"radiogroup\" data-style=\"tabs\"><label><input type=\"radio\" name=\"tab\"> One</label><label><input type=\"radio\" name=\"tab\"> Two</label></div><button>Go</button>")]
    [InlineData("<i data-icon=\"Pin\"></i>")]
    [InlineData("<input type=\"range\"><progress value=\"3\" max=\"10\"></progress>")]
    [InlineData("<input type=\"text\">")]
    public void UniversalReset_IsNoProblemOnTablesTabsAndButtons(string content)
    {
        var t = HtmlPrototype.Translate(Reset + Body + content + "</body></html>", null);
        t.Problems.ShouldBeEmpty(string.Join("; ", t.Problems.Select(p => p.ToString())));
    }

    private const string TextReset = "<html><head><style>* { color: var(--BodyText); font-size: 14px; font-weight: bold; font-family: monospace; text-align: left; }</style></head>";

    [Theory]
    [InlineData("<table><thead><tr><th>A</th></tr></thead><tbody><tr><td>a</td></tr></tbody></table>")]
    [InlineData("<i data-icon=\"Pin\"></i>")]
    [InlineData("<input type=\"range\">")]
    [InlineData("<progress value=\"3\" max=\"10\"></progress>")]
    [InlineData("<input type=\"text\">")]
    [InlineData("<button>Go</button>")]
    public void UniversalTextReset_IsNoProblem(string content)
    {
        var t = HtmlPrototype.Translate(TextReset + Body + content + "</body></html>", null);
        t.Problems.ShouldBeEmpty(string.Join("; ", t.Problems.Select(p => p.ToString())));
    }

    [Theory]
    [InlineData("width: 80px;", "width")]
    [InlineData("height: 20px;", "height")]
    public void UniversalCellSize_IsNeitherAProblemNorEmittedOnACell(string decl, string prop)
    {
        var html = "<html><head><style>* { " + decl + " }</style></head>" + Body
            + "<table><thead><tr><th>A</th></tr></thead><tbody><tr><td>a</td></tr></tbody></table></body></html>";
        var t = HtmlPrototype.Translate(html, null);
        t.Problems.ShouldBeEmpty(string.Join("; ", t.Problems.Select(p => p.ToString())));
        var row = Child(Child(Root(Translate(html)), 0), 0);
        var cell = Child(row, 0);
        cell.TryGetProperty(prop, out _).ShouldBeFalse();
        if (prop == "width")
        {
            row.TryGetProperty(prop, out _).ShouldBeFalse();
        }
    }

    [Theory]
    [InlineData("* { display: block; }")]
    [InlineData("* { width: auto; height: auto; }")]
    [InlineData("*:hover { background-color: red; }")]
    public void UniversalLayoutAndHoverReset_IsNoProblemOverATable(string rule)
    {
        var html = "<html><head><style>" + rule + "</style></head>" + Body
            + "<table><thead><tr><th>A</th></tr></thead><tbody><tr><td>a</td></tr></tbody></table></body></html>";
        var t = HtmlPrototype.Translate(html, null);
        t.Problems.ShouldBeEmpty(string.Join("; ", t.Problems.Select(p => p.ToString())));
    }

    [Theory]
    [InlineData(".b { color: red; }", "<button class=\"b\">Go</button>")]
    [InlineData(".x * { color: red; }", "<div class=\"x\"><button>Go</button></div>")]
    public void NamedOrScopedRule_IsStillAProblemOnAButton(string rule, string content)
    {
        var t = HtmlPrototype.Translate("<html><head><style>" + rule + "</style></head>" + Body + content + "</body></html>", null);
        t.Problems.ShouldContain(p => p.ToString().Contains("color"));
    }

    [Fact]
    public void ScopedStarRule_IsStillAProblemOnATableHeader()
    {
        var html = "<html><head><style>.x * { padding: 4px; }</style></head>" + Body
            + "<div class=\"x\"><table><thead><tr><th>A</th></tr></thead><tbody><tr><td>a</td></tr></tbody></table></div></body></html>";
        HtmlPrototype.Translate(html, null).Problems.ShouldContain(p => p.ToString().Contains("padding"));
    }

    [Fact]
    public void RuleNamingTheElement_IsStillAProblemOnATableHeader()
    {
        var html = "<html><head><style>th { padding: 4px; }</style></head>" + Body
            + "<table><thead><tr><th>A</th></tr></thead><tbody><tr><td>a</td></tr></tbody></table></body></html>";
        var t = HtmlPrototype.Translate(html, null);
        t.Problems.ShouldContain(p => p.ToString().Contains("padding"));
    }

    [Fact]
    public void ClassRuleOnTheadBackground_IsStillAProblem()
    {
        var html = "<html><head><style>.hd { background-color: red; }</style></head>" + Body
            + "<table><thead class=\"hd\"><tr><th>A</th></tr></thead><tbody><tr><td>a</td></tr></tbody></table></body></html>";
        var t = HtmlPrototype.Translate(html, null);
        t.Problems.ShouldContain(p => p.ToString().Contains("background-color"));
    }

    [Fact]
    public void Table_HeaderWidthsAreItsColumnsAndEachRowATableRow()
    {
        var html = Body + "<table><thead><tr><th style=\"width:160px\">File</th><th>Kind</th></tr></thead>"
            + "<tbody><tr data-action=\"set:pick=1\" data-selected-when=\"pick=1\"><td>a.fits</td><td>light</td></tr><tr><td>b.fits</td><td></td></tr></tbody></table></body>";
        var t = Child(Root(Translate(html)), 0);

        Str(t, "kind").ShouldBe("table");
        t.GetProperty("columns").EnumerateArray().Select(o => o.GetString()).ShouldBe(["File", "Kind"]);
        var widths = t.GetProperty("columnWidths");
        widths[0].GetDouble().ShouldBe(160);
        widths[1].GetString().ShouldBe("star");
        t.GetProperty("children").GetArrayLength().ShouldBe(2);

        var first = Child(t, 0);
        Str(first, "kind").ShouldBe("tableRow");
        Str(first, "action").ShouldBe("set:pick=1");
        Str(first, "selectedWhen").ShouldBe("pick=1");
        Str(Child(first, 0), "text").ShouldBe("a.fits");

        // An empty cell keeps its column: the second row still has two cells.
        Child(t, 1).GetProperty("children").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public void Table_WithNoWidthsSharesItsWidthAndATbodyPassesItsTextColourToTheCells()
    {
        var html = Body + "<table><tr><th>A</th><th>B</th></tr><tbody style=\"color:var(--Accent)\"><tr><td>a</td><td><button>Go</button><span>x</span></td></tr></tbody></table></body>";
        var t = Child(Root(Translate(html)), 0);

        t.TryGetProperty("columnWidths", out _).ShouldBeFalse();
        var row = Child(t, 0);
        Str(Child(row, 0), "color").ShouldBe("Accent");
        var stacked = Child(row, 1);
        Str(stacked, "kind").ShouldBe("vstack");
        stacked.GetProperty("children").GetArrayLength().ShouldBe(2);
    }

    [Theory]
    [InlineData("display:flex", "hstack")]
    [InlineData("display:FLEX", "hstack")]
    [InlineData("display:flex;flex-direction:column;gap:8px", "vstack")]
    [InlineData("display:grid;grid-template-columns:1fr 1fr", "grid")]
    [InlineData("display:Grid;grid-template-columns:1fr 1fr", "grid")]
    public void EmptyFlexOrGridDiv_StaysAContainer(string style, string kind)
    {
        var n = Child(Root(Translate(Body + "<div style=\"" + style + "\"></div></body>")), 0);

        Str(n, "kind").ShouldBe(kind);
        n.TryGetProperty("children", out var children).ShouldBe(children.ValueKind == JsonValueKind.Array);
        if (children.ValueKind == JsonValueKind.Array)
        {
            children.GetArrayLength().ShouldBe(0);
        }

        if (style.Contains("gap"))
        {
            n.GetProperty("gap").GetDouble().ShouldBe(8);
        }
    }

    [Fact]
    public void EmptyBlockDiv_IsASpacer()
    {
        Str(Child(Root(Translate(Body + "<div style=\"height:8px\"></div></body>")), 0), "kind").ShouldBe("spacer");
    }

    private static bool Stretched(JsonElement n) => n.TryGetProperty("width", out var w) && w.ValueKind == JsonValueKind.String && w.GetString() == "star";

    private static JsonElement Column(string style, string children)
        => Child(Root(Translate("<html>" + Body + "<div style=\"display:flex;flex-direction:column;" + style + "\">" + children + "</div></body></html>")), 0);

    [Fact]
    public void FlexColumnChild_Stretches()
    {
        var col = Column("", "<div style=\"display:flex\"><span>a</span></div><p>text</p><input type=\"text\" name=\"t\">");
        Child(col, 0).GetProperty("kind").GetString().ShouldBe("hstack");
        Stretched(Child(col, 0)).ShouldBeTrue();
        Stretched(Child(col, 1)).ShouldBeTrue();
        Stretched(Child(col, 2)).ShouldBeTrue();
    }

    [Theory]
    [InlineData("align-items:center")]
    [InlineData("align-items:start")]
    [InlineData("align-items:flex-start")]
    [InlineData("align-items:end")]
    [InlineData("align-items:flex-end")]
    public void FlexColumnAlignItems_TurnsStretchOff(string style)
        => Stretched(Child(Column(style, "<p>text</p>"), 0)).ShouldBeFalse();

    [Fact]
    public void FlexColumnAlignItemsStretch_IsAcceptedAndStretches()
        => Stretched(Child(Column("align-items:stretch", "<p>text</p>"), 0)).ShouldBeTrue();

    [Fact]
    public void FlexColumnChildWithAWidth_KeepsIt()
    {
        var col = Column("", "<div style=\"width:50px\"><span>a</span></div><div style=\"width:100%\"><span>b</span></div><div style=\"flex-grow:1\"><span>c</span></div>");
        Child(col, 0).GetProperty("width").GetDouble().ShouldBe(50);
        Stretched(Child(col, 1)).ShouldBeTrue();
        Stretched(Child(col, 2)).ShouldBeTrue(); // flex-grow is the main axis (height); the cross axis still stretches
        Child(col, 2).GetProperty("height").GetString().ShouldBe("star:1");
    }

    [Fact]
    public void BlockFlow_StretchesBlockLevelAndKeepsInlineLevelAtItsOwnWidth()
    {
        var root = Root(Translate("<html>" + Body + "<div><p>a</p><span>b</span><button>c</button><a data-action=\"goto:main\">d</a><div style=\"display:flex\"><span>e</span></div></div></body></html>"));
        var block = Child(root, 0);
        Stretched(Child(block, 0)).ShouldBeTrue();
        Stretched(Child(block, 1)).ShouldBeFalse();
        Stretched(Child(block, 2)).ShouldBeFalse();
        Stretched(Child(block, 3)).ShouldBeFalse();
        Stretched(Child(block, 4)).ShouldBeTrue();
    }

    [Fact]
    public void WrapChildren_AreNotStretched()
    {
        var root = Root(Translate("<html>" + Body + "<div style=\"display:flex;flex-wrap:wrap\"><div style=\"display:flex\"><span>a</span></div></div></body></html>"));
        Stretched(Child(Child(root, 0), 0)).ShouldBeFalse();
    }

    [Fact]
    public void KindsThatDrawAtTheLeftOfTheirWidth_KeepTheirOwnWidthInAColumn()
    {
        var col = Column("", "<a data-action=\"goto:main\">link</a><i data-icon=\"Pin\"></i><input type=\"checkbox\" role=\"switch\" name=\"s\">");
        for (var i = 0; i < 3; i++)
        {
            Stretched(Child(col, i)).ShouldBeFalse();
        }
    }

    [Fact]
    public void Controls_InARowKeepBrowserWidthsAndASelectIsAuto()
    {
        var root = Root(Translate(Body + "<div style=\"display:flex\"><input type=\"range\" name=\"a\"><input type=\"text\" name=\"b\"><progress value=\"1\"></progress><select name=\"c\"><option>x</option></select></div></body>"));
        var row = Child(root, 0);

        Child(row, 0).GetProperty("width").GetDouble().ShouldBe(130);
        Child(row, 1).GetProperty("width").GetDouble().ShouldBe(170);
        Child(row, 2).GetProperty("width").GetDouble().ShouldBe(160);
        Str(Child(row, 3), "width").ShouldBe("auto");
    }

    [Fact]
    public void Controls_InAStretchingColumnFillAndFlexGrowAndWidthStillWin()
    {
        var root = Root(Translate(Body + "<div style=\"display:flex;flex-direction:column\"><input type=\"text\" name=\"b\"><progress value=\"1\"></progress></div>"
            + "<div style=\"display:flex\"><input type=\"text\" name=\"c\" style=\"flex-grow:1\"><input type=\"range\" name=\"d\" style=\"width:50px\"></div></body>"));
        var column = Child(root, 0);
        var row = Child(root, 1);

        Str(Child(column, 0), "width").ShouldBe("star");
        Str(Child(column, 1), "width").ShouldBe("star");
        Str(Child(row, 0), "width").ShouldBe("star:1");
        Child(row, 1).GetProperty("width").GetDouble().ShouldBe(50);
    }

    [Fact]
    public void Label_ForACheckboxStillLabelsItAndAnIconWithoutFontSizeDraws14()
    {
        var root = Root(Translate(Body + "<input type=\"checkbox\" id=\"k\" name=\"k\"><label for=\"k\">Keep</label><i data-icon=\"Pin\"></i><i data-icon=\"Pin\" style=\"font-size:20px\"></i></body>"));

        root.GetProperty("children").GetArrayLength().ShouldBe(3);
        Str(Child(root, 0), "label").ShouldBe("Keep");
        Child(root, 1).GetProperty("iconSize").GetDouble().ShouldBe(14);
        Child(root, 2).GetProperty("iconSize").GetDouble().ShouldBe(20);
    }

    private static JsonElement Boxed(string style, string head = "")
        => Child(Root(Translate(head + Body + "<div style=\"" + style + "\"><p>x</p></div></body>")), 0);

    [Fact]
    public void ContentBox_WidthAndHeightGainThePadding()
    {
        var n = Boxed("width:100px;height:40px;padding:8px");

        n.GetProperty("width").GetDouble().ShouldBe(116);
        n.GetProperty("height").GetDouble().ShouldBe(56);
    }

    [Fact]
    public void ContentBox_WidthAndHeightGainPaddingAndBorder()
    {
        var n = Boxed("width:100px;height:40px;padding:8px;border:2px solid #888");

        n.GetProperty("width").GetDouble().ShouldBe(120);
        n.GetProperty("height").GetDouble().ShouldBe(60);
    }

    [Fact]
    public void ContentBox_ABorderColourWithNoWidthCountsOne()
    {
        Boxed("width:100px;border-color:#888").GetProperty("width").GetDouble().ShouldBe(102);
        Boxed("width:100px;border:none").GetProperty("width").GetDouble().ShouldBe(100);
    }

    [Fact]
    public void ContentBox_UnevenAxesUseTheirOwnPadding()
    {
        var n = Boxed("width:100px;height:40px;padding:4px 10px");

        n.GetProperty("width").GetDouble().ShouldBe(120);
        n.GetProperty("height").GetDouble().ShouldBe(48);
    }

    [Fact]
    public void BorderBox_KeepsTheLengthAsWritten()
    {
        var n = Boxed("box-sizing:border-box;width:100px;height:40px;padding:8px;border:2px solid #888");

        n.GetProperty("width").GetDouble().ShouldBe(100);
        n.GetProperty("height").GetDouble().ShouldBe(40);
    }

    [Fact]
    public void UniversalReset_MakesEveryElementBorderBox()
    {
        var n = Boxed("width:100px;padding:8px", "<style>* { box-sizing: border-box; }</style>");

        n.GetProperty("width").GetDouble().ShouldBe(100);
    }

    [Fact]
    public void BoxSizing_IsNotInherited()
    {
        var n = Boxed("width:100px;padding:8px", "<style>body { box-sizing: border-box; }</style>");

        n.GetProperty("width").GetDouble().ShouldBe(116);
    }

    [Fact]
    public void BoxSizing_UnknownValueIsAProblemAtTheValue()
    {
        var html = Body + "<div style=\"box-sizing:padding-box;width:10px\"><p>x</p></div></body>";
        var t = HtmlPrototype.Translate(html);

        t.Problems.ShouldContain(p => p.Subject == "box-sizing" && p.Column == Col(html, "padding-box"), string.Join("; ", t.Problems));
    }

    [Fact]
    public void ContentBox_DockPinnedSideTakesItsFoldedSize()
    {
        var doc = Translate(Body + "<div data-dock><div data-side=\"left\" style=\"width:90px;padding:12px\"><p>l</p></div>"
            + "<div data-side=\"top\" style=\"height:32px;padding:6px 0\"><p>t</p></div><div><p>fill</p></div></div></body>");

        var dock = Child(Root(doc), 0);
        Child(dock, 0).GetProperty("size").GetDouble().ShouldBe(114);
        Child(dock, 1).GetProperty("size").GetDouble().ShouldBe(44);
    }

    [Fact]
    public void ContentBox_LeavesAutoStarFlexGrowBodyAlone()
    {
        Str(Boxed("width:auto;padding:8px"), "width").ShouldBe("auto");
        Str(Boxed("width:100%;padding:8px"), "width").ShouldBe("star");
        var row = Child(Root(Translate("<html>" + Body + "<div style=\"display:flex\"><div style=\"flex-grow:1;padding:8px\"><p>x</p></div></div></body></html>")), 0);
        Str(Child(row, 0), "width").ShouldStartWith("star");
        var doc = Translate("<html><body style=\"width:360px;height:640px;padding:10px\"><p>x</p></body></html>");
        doc.GetProperty("width").GetDouble().ShouldBe(360);
        doc.GetProperty("height").GetDouble().ShouldBe(640);
    }

    [Fact]
    public void BoxSizingReset_OnEveryElementForm_IsNeverAProblem()
    {
        var html = "<html><head><style>* { box-sizing: border-box; }</style></head><body style=\"width:360px;height:640px\">"
            + "<section data-screen=\"a\" id=\"a\"><div data-dock><div data-side=\"left\" style=\"width:90px\"><p>l</p></div><div>"
            + "<select name=\"s\"><option>one</option><option>two</option></select>"
            + "<button>b</button><a href=\"#\">l</a><i>i</i><input type=\"text\"><input type=\"range\"><input type=\"checkbox\"><progress value=\"1\" max=\"2\"></progress>"
            + "<label for=\"s\">pick</label><img src=\"x.png\" width=\"10\" height=\"10\"><canvas width=\"10\" height=\"10\"></canvas>"
            + "</div></div></section></body></html>";
        var t = HtmlPrototype.Translate(html);

        t.Problems.Where(p => p.Subject == "box-sizing").ShouldBeEmpty(string.Join("; ", t.Problems));
    }

    private static JsonElement Control(string element)
        => Child(Root(Translate(Body + element + "</body>")), 0);

    [Fact]
    public void FormControls_AreBorderBox_AsBrowsersDrawThem()
    {
        Control("<button style=\"width:100px;padding:4px 8px\">go</button>").GetProperty("width").GetDouble().ShouldBe(100);
        Control("<select name=\"s\" style=\"width:120px;padding:4px 8px\"><option>one</option></select>").GetProperty("width").GetDouble().ShouldBe(120);
        Control("<progress value=\"1\" max=\"2\" style=\"width:120px;padding:4px 8px\"></progress>").GetProperty("width").GetDouble().ShouldBe(120);
    }

    [Fact]
    public void TextInputAndRange_AreContentBox_AsBrowsersDrawThem()
    {
        // Headless Edge draws both 218 wide (offsetWidth) with this style.
        const string style = "width:200px;padding:4px 8px;border:1px solid #888888";
        Control("<input type=\"text\" name=\"t\" style=\"" + style + "\">").GetProperty("width").GetDouble().ShouldBe(218);
        Control("<input type=\"range\" name=\"r\" style=\"" + style + "\">").GetProperty("width").GetDouble().ShouldBe(218);
        Control("<input type=\"text\" name=\"t\" style=\"width:200px;border:1px solid #888888\">").GetProperty("width").GetDouble().ShouldBe(202);
    }

    [Fact]
    public void FormControls_ExplicitContentBoxStillFolds()
    {
        Control("<button style=\"width:100px;padding:4px 8px;box-sizing:content-box\">go</button>").GetProperty("width").GetDouble().ShouldBe(116);
    }
}
