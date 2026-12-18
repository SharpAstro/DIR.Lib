using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.Loader;
using DIR.Lib.Html;
using DIR.Lib.Prototyping;
using DIR.Lib.SourceGenerators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using SourceText = Microsoft.CodeAnalysis.Text.SourceText;
using Shouldly;
using Xunit;

namespace DIR.Lib.Tests;

/// <summary>What the typed harness compiled beside a generated class exposes to the test (the harness news the class, subscribes and reads).</summary>
public interface IHtmlProbe
{
    PrototypePlayer<RgbaImage> Play(Renderer<RgbaImage> renderer, UiTheme theme);

    PrototypePlayer<RgbaImage> PlayFaces(Renderer<RgbaImage> renderer, UiTheme theme, PrototypeFaces faces);

    PrototypeState State { get; }

    PrototypeDocument Document { get; }

    string Json { get; }

    string[] ScreenIds { get; }

    int Saved { get; }

    int Resets { get; }

    int DarkModeChanges { get; }

    int UserNameChanges { get; }

    bool DarkMode { get; set; }

    string UserName { get; set; }
}

/// <summary>The harness of the control binds (#374): a select, a range, a radio group and a switch as typed properties.</summary>
public interface IControlsProbe
{
    PrototypeState State { get; }

    PrototypePlayer<RgbaImage> Play(Renderer<RgbaImage> renderer, UiTheme theme);

    string Flavor { get; set; }

    double Level { get; set; }

    string Size { get; set; }

    bool Airplane { get; set; }

    int FlavorChanges { get; }

    int LevelChanges { get; }

    int SizeChanges { get; }

    int AirplaneChanges { get; }
}

/// <summary>
/// The #370 source generator, driven with <see cref="CSharpGeneratorDriver"/> over fixture HTML: the generated class
/// compiles against DIR.Lib, a press routed through <see cref="InputRouter"/> reaches its events and properties,
/// every <c>DIRHTML</c> diagnostic has a case, and the incremental pipeline reruns only what changed. All in memory.
/// </summary>
public sealed class HtmlUiGeneratorTests
{
    private static readonly string FixtureDir = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Html");

    private const string SettingsHarness = """
        using DIR.Lib;
        using SharpAstro.Raster;
        using DIR.Lib.Prototyping;

        namespace Harness;

        public sealed class Probe : DIR.Lib.Tests.IHtmlProbe
        {
            private readonly Demo.Settings _ui = new();

            public Probe()
            {
                _ui.SaveClicked += () => Saved++;
                _ui.ResetAllClicked += () => Resets++;
                _ui.DarkModeChanged += () => DarkModeChanges++;
                _ui.UserNameChanged += () => UserNameChanges++;
            }

            public PrototypePlayer<RgbaImage> Play(Renderer<RgbaImage> renderer, UiTheme theme) => _ui.Play(renderer, theme, "stub.ttf");

            public PrototypePlayer<RgbaImage> PlayFaces(Renderer<RgbaImage> renderer, UiTheme theme, PrototypeFaces faces) => _ui.Play(renderer, theme, faces);

            public PrototypeState State => _ui.State;

            public PrototypeDocument Document => Demo.Settings.Document;

            public string Json => Demo.Settings.PrototypeJson;

            public string[] ScreenIds => [Demo.Settings.Screens.General, Demo.Settings.Screens.Advanced];

            public int Saved { get; private set; }

            public int Resets { get; private set; }

            public int DarkModeChanges { get; private set; }

            public int UserNameChanges { get; private set; }

            public bool DarkMode { get => _ui.DarkMode; set => _ui.DarkMode = value; }

            public string UserName { get => _ui.UserName; set => _ui.UserName = value; }
        }
        """;

    private sealed class TestText(string path, string text) : AdditionalText
    {
        public override string Path => path;

        public override SourceText? GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }

    private sealed class Map(IReadOnlyDictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value)
        {
            if (values.TryGetValue(key, out var v))
            {
                value = v;
                return true;
            }

            value = null;
            return false;
        }
    }

    private sealed class Options(
        IReadOnlyDictionary<string, string> global,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> perFile) : AnalyzerConfigOptionsProvider
    {
        private static readonly Dictionary<string, string> Empty = [];

        public override AnalyzerConfigOptions GlobalOptions => new Map(global);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Map(Empty);

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile)
            => new Map(perFile.TryGetValue(textFile.Path, out var m) ? m : Empty);
    }

    private static string Fixture(string name) => File.ReadAllText(Path.Combine(FixtureDir, name));

    private static AdditionalText Text(string path, string text) => new TestText(path, text);

    private static AdditionalText FixtureText(string name) => Text("C:/proj/ui/" + name, Fixture(name));

    private static AnalyzerConfigOptionsProvider Config(string? rootNamespace = "Demo",
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? perFile = null)
    {
        var global = new Dictionary<string, string>();
        if (rootNamespace is not null)
        {
            global["build_property.RootNamespace"] = rootNamespace;
        }

        return new Options(global, perFile ?? new Dictionary<string, IReadOnlyDictionary<string, string>>());
    }

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Metadata(string path, string? ns = null, string? className = null)
    {
        var map = new Dictionary<string, string>();
        if (ns is not null)
        {
            map["build_metadata.AdditionalFiles.Namespace"] = ns;
        }

        if (className is not null)
        {
            map["build_metadata.AdditionalFiles.ClassName"] = className;
        }

        return new Dictionary<string, IReadOnlyDictionary<string, string>> { [path] = map };
    }

    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Latest);

    private static MetadataReference[] References()
    {
        var platform = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string
            ?? throw new InvalidOperationException("no trusted platform assemblies to compile the probe against");
        return platform.Split(Path.PathSeparator)
            .Append(typeof(SignalBus).Assembly.Location)
            .Append(typeof(RgbaImage).Assembly.Location)
            .Append(typeof(IHtmlProbe).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToArray();
    }

    private static CSharpCompilation Compilation(params string[] sources)
        => CSharpCompilation.Create("Probe" + Guid.NewGuid().ToString("N"),
            sources.Select(s => CSharpSyntaxTree.ParseText(s, ParseOptions)).ToArray(),
            References(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    private static GeneratorDriver NewDriver(IEnumerable<AdditionalText> texts, AnalyzerConfigOptionsProvider config)
        => CSharpGeneratorDriver.Create(
            [new HtmlUiGenerator().AsSourceGenerator()],
            texts,
            ParseOptions,
            config,
            new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

    private sealed record Run(Compilation Output, ImmutableArray<Diagnostic> Diagnostics, GeneratorDriver Driver)
    {
        public IEnumerable<SyntaxTree> Generated => Output.SyntaxTrees.Where(t => t.FilePath.EndsWith(".g.cs", StringComparison.Ordinal));

        public string Source(string hint) => Generated.Single(t => t.FilePath.EndsWith(hint, StringComparison.Ordinal)).ToString();
    }

    private static Run Generate(IEnumerable<AdditionalText> texts, AnalyzerConfigOptionsProvider? config = null, params string[] sources)
    {
        var driver = NewDriver(texts, config ?? Config());
        driver = driver.RunGeneratorsAndUpdateCompilation(Compilation(sources), out var output, out var diagnostics);
        return new Run(output, diagnostics, driver);
    }

    private static IEnumerable<AdditionalText> SettingsFiles() => [FixtureText("settings.html"), FixtureText("settings.css")];

    private static (IHtmlProbe Probe, AssemblyLoadContext Context) LoadProbe(Run run)
    {
        using var image = new MemoryStream();
        var emitted = run.Output.Emit(image, cancellationToken: TestContext.Current.CancellationToken);
        emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        emitted.Success.ShouldBeTrue();
        image.Position = 0;
        var context = new AssemblyLoadContext(null, isCollectible: true);
        var assembly = context.LoadFromStream(image);
        var probe = (IHtmlProbe)Activator.CreateInstance(assembly.GetType("Harness.Probe", throwOnError: true)!)!;
        return (probe, context);
    }

    private sealed class Rig
    {
        private readonly RectF32 _bounds = new(0, 0, 360, 260);

        public Rig(IHtmlProbe probe) : this(probe.Play(new DeclarationStubRenderer(360, 260), PrototypeKit.Theme))
        {
        }

        public Rig(PrototypePlayer<RgbaImage> player)
        {
            Player = player;
            Router = new InputRouter(Player.Ui, new BackgroundTaskTracker(), () => { }) { Widgets = () => [Player] };
            Paint();
        }

        public PrototypePlayer<RgbaImage> Player { get; }

        public InputRouter Router { get; }

        public void Paint()
        {
            Player.Render(_bounds);
            Router.AfterPaint();
        }

        public void Press(Func<HitResult, bool> match)
        {
            var r = Player.GetRegisteredRegions().First(region => region.Result is { } hit && match(hit));
            var x = r.X + r.Width / 2f;
            var y = r.Y + r.Height / 2f;
            Router.Handle(new InputEvent.MouseMove(x, y));
            Paint();
            Router.Handle(new InputEvent.MouseDown(x, y, MouseButton.Left, InputModifier.None, 1));
            Router.Handle(new InputEvent.MouseUp(x, y, MouseButton.Left));
            Paint();
        }
    }

    // ---- the generated class ----

    [Fact]
    public void GeneratedCodeCompilesAgainstDirLibWithNoDiagnostic()
    {
        var run = Generate(SettingsFiles(), sources: SettingsHarness);

        run.Diagnostics.ShouldBeEmpty();
        run.Generated.Count().ShouldBe(1);
        run.Output.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(d => d.Severity >= DiagnosticSeverity.Warning).ShouldBeEmpty();
        using var image = new MemoryStream();
        run.Output.Emit(image, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
    }

    [Fact]
    public void TheGeneratedSourceNamesTheFileAndDeclaresNullableAndNoReflection()
    {
        var run = Generate(SettingsFiles(), sources: SettingsHarness);

        var source = run.Source("Demo.Settings.g.cs");
        source.ShouldStartWith("// <auto-generated/>");
        source.ShouldContain("#nullable enable");
        source.ShouldContain("namespace Demo", Case.Sensitive);
        source.ShouldContain("public partial class Settings", Case.Sensitive);
        source.ShouldContain("public event global::System.Action? SaveClicked;", Case.Sensitive);
        source.ShouldContain("public event global::System.Action? ResetAllClicked;", Case.Sensitive);
        source.ShouldContain("public bool DarkMode", Case.Sensitive);
        source.ShouldContain("public string UserName", Case.Sensitive);
    }

    [Fact]
    public void ThePrototypeJsonIsTheTranslationAndLoadsOnceWithTheScreenConstants()
    {
        var run = Generate(SettingsFiles(), sources: SettingsHarness);
        var (probe, context) = LoadProbe(run);
        try
        {
            var expected = HtmlPrototype.Translate(Fixture("settings.html"), href => href == "settings.css" ? Fixture("settings.css") : null);
            expected.Problems.ShouldBeEmpty();
            probe.Json.ShouldBe(expected.Json);
            probe.Document.ShouldBeSameAs(probe.Document);
            probe.Document.Screens.Select(s => s.Id).ShouldBe(["general", "advanced"]);
            probe.ScreenIds.ShouldBe(["general", "advanced"]);
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void APressOnTheSaveButtonRoutedThroughTheInputRouterRaisesSaveClicked()
    {
        var (probe, context) = LoadProbe(Generate(SettingsFiles(), sources: SettingsHarness));
        try
        {
            var rig = new Rig(probe);
            probe.Saved.ShouldBe(0);

            rig.Press(h => h is HitResult.ButtonHit { Action: "save" });

            probe.Saved.ShouldBe(1);
            probe.Resets.ShouldBe(0);
            rig.Player.CurrentScreen.Id.ShouldBe("general");
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void ACallOnAnotherScreenRaisesItsOwnEvent()
    {
        var (probe, context) = LoadProbe(Generate(SettingsFiles(), sources: SettingsHarness));
        try
        {
            var rig = new Rig(probe);
            rig.Player.Goto("advanced").ShouldBeTrue();
            rig.Paint();

            rig.Press(h => h is HitResult.ButtonHit { Action: "call:reset_all" });

            probe.Resets.ShouldBe(1);
            probe.Saved.ShouldBe(0);
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void ACheckboxPressFlipsItsBoolPropertyAndRaisesItsChangeEvent()
    {
        var (probe, context) = LoadProbe(Generate(SettingsFiles(), sources: SettingsHarness));
        try
        {
            var rig = new Rig(probe);
            probe.DarkMode.ShouldBeFalse();

            rig.Press(h => h is HitResult.ButtonHit { Action: "Dark mode" });

            probe.DarkMode.ShouldBeTrue();
            probe.DarkModeChanges.ShouldBe(1);
            probe.State.GetBool("dark_mode").ShouldBeTrue();

            rig.Press(h => h is HitResult.ButtonHit { Action: "Dark mode" });

            probe.DarkMode.ShouldBeFalse();
            probe.DarkModeChanges.ShouldBe(2);
            probe.UserNameChanges.ShouldBe(0);
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void ATextPropertyReadsAndWritesTheStateAndRaisesItsChangeEventOnlyOnAChange()
    {
        var (probe, context) = LoadProbe(Generate(SettingsFiles(), sources: SettingsHarness));
        try
        {
            probe.UserName.ShouldBe("");

            probe.UserName = "Ada";
            probe.UserName = "Ada";

            probe.UserName.ShouldBe("Ada");
            probe.State.Get("user_name").ShouldBe("Ada");
            probe.UserNameChanges.ShouldBe(1);
            probe.DarkModeChanges.ShouldBe(0);

            probe.State.Set("user_name", "Grace");

            probe.UserName.ShouldBe("Grace");
            probe.UserNameChanges.ShouldBe(2);
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void SeveralPlayersShareTheInstanceStateAndRaiseTheSameEvents()
    {
        var (probe, context) = LoadProbe(Generate(SettingsFiles(), sources: SettingsHarness));
        try
        {
            var first = new Rig(probe);
            var second = probe.PlayFaces(new DeclarationStubRenderer(360, 260), PrototypeKit.Theme, new PrototypeFaces { Regular = "stub.ttf" });
            second.State.ShouldBeSameAs(probe.State);
            first.Player.State.ShouldBeSameAs(probe.State);

            probe.UserName = "shared";

            first.Player.State.Get("user_name").ShouldBe("shared");
            second.State.Get("user_name").ShouldBe("shared");
            probe.UserNameChanges.ShouldBe(1);

            first.Press(h => h is HitResult.ButtonHit { Action: "save" });
            probe.Saved.ShouldBe(1);
        }
        finally
        {
            context.Unload();
        }
    }

    [Theory]
    [InlineData("form.html")]
    [InlineData("screens.html")]
    [InlineData("toolbar.html")]
    [InlineData("leaves.html")]
    [InlineData("layout.html")]
    [InlineData("settings.html")]
    [InlineData("controls.html")]
    public void TheFixturesGenerateWithNoDiagnostic(string html)
    {
        var all = Directory.GetFiles(FixtureDir, "*.css").Select(p => Text("C:/proj/ui/" + Path.GetFileName(p), File.ReadAllText(p)))
            .Append(FixtureText(html));

        // screens.html would give the class Screens, the name of the generated nested class, so it is renamed (see the DIRHTML002 case).
        var className = html == "screens.html" ? "ScreensUi" : null;
        var run = Generate(all, Config("Demo", Metadata("C:/proj/ui/" + html, className: className)));

        run.Diagnostics.ShouldBeEmpty();
        var name = Path.GetFileNameWithoutExtension(html);
        var hint = "Demo." + (className ?? char.ToUpperInvariant(name[0]) + name[1..]) + ".g.cs";
        run.Source(hint).ShouldContain("PrototypeJson");
        run.Output.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    }

    [Fact]
    public void WithNoHtmlTheGeneratorIsInert()
    {
        var run = Generate([Text("C:/proj/readme.txt", "hello"), Text("C:/proj/a.css", "p { color: red; }")]);

        run.Diagnostics.ShouldBeEmpty();
        run.Generated.ShouldBeEmpty();
    }

    // ---- name and namespace ----

    [Fact]
    public void TheClassNameIsThePascalCaseOfTheFileNameInTheRootNamespace()
    {
        var run = Generate([Text("C:/proj/ui/save-all.html", Fixture("form.html"))], Config("My.App"));

        run.Diagnostics.ShouldBeEmpty();
        var source = run.Source("My.App.SaveAll.g.cs");
        source.ShouldContain("namespace My.App", Case.Sensitive);
        source.ShouldContain("public partial class SaveAll", Case.Sensitive);
        source.ShouldContain("CreateAccountClicked", Case.Sensitive);
    }

    [Fact]
    public void TheNamespaceAndClassNameMetadataOverrideBoth()
    {
        const string path = "C:/proj/ui/save-all.html";
        var run = Generate([Text(path, Fixture("form.html"))], Config("My.App", Metadata(path, "Other.Place", "Dialog")));

        run.Diagnostics.ShouldBeEmpty();
        var source = run.Source("Other.Place.Dialog.g.cs");
        source.ShouldContain("namespace Other.Place", Case.Sensitive);
        source.ShouldContain("public partial class Dialog", Case.Sensitive);
        source.ShouldNotContain("SaveAll", Case.Sensitive);
        run.Output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    }

    [Fact]
    public void WithNoRootNamespaceTheClassIsInTheGlobalNamespace()
    {
        var run = Generate([Text("C:/proj/ui/form.html", Fixture("form.html"))], Config(rootNamespace: null));

        run.Diagnostics.ShouldBeEmpty();
        var source = run.Source("Form.g.cs");
        source.ShouldNotContain("namespace ", Case.Sensitive);
        run.Output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    }

    [Fact]
    public void ARootNamespaceThatIsNoIdentifierIsMadeOneInsteadOfFailingTheBuild()
    {
        var run = Generate([Text("C:/proj/ui/form.html", Fixture("form.html"))], Config("My-App.2nd"));

        run.Diagnostics.ShouldBeEmpty();
        run.Source("My_App._2nd.Form.g.cs").ShouldContain("namespace My_App._2nd", Case.Sensitive);
    }

    // ---- DIRHTML001: translation problems at their line and column ----

    private static void ShouldBeAt(Diagnostic d, string id, string path, int line, int column)
    {
        d.Id.ShouldBe(id);
        d.Severity.ShouldBe(DiagnosticSeverity.Error);
        var span = d.Location.GetLineSpan();
        span.Path.ShouldBe(path);
        span.StartLinePosition.Line.ShouldBe(line - 1);
        span.StartLinePosition.Character.ShouldBe(column - 1);
    }

    [Fact]
    public void ABadCssPropertyInTheHtmlIsDIRHTML001AtItsLineAndColumn()
    {
        const string html = "<!DOCTYPE html>\n<html>\n<head><title>Bad</title></head>\n"
            + "<body style=\"width:200px;height:100px\">\n  <p style=\"colour:red\">Hello</p>\n</body>\n</html>\n";
        const string path = "C:/proj/ui/bad.html";
        var expected = HtmlPrototype.Translate(html).Problems.ShouldHaveSingleItem();
        expected.Line.ShouldBe(5);

        var run = Generate([Text(path, html)]);

        var d = run.Diagnostics.ShouldHaveSingleItem();
        ShouldBeAt(d, "DIRHTML001", path, expected.Line, expected.Column);
        d.GetMessage().ShouldContain("colour");
        run.Generated.ShouldBeEmpty();
    }

    [Fact]
    public void ABadCssPropertyInALinkedStylesheetIsDIRHTML001AtItsLineAndColumnInTheCss()
    {
        const string html = "<!DOCTYPE html>\n<html>\n<head><title>Bad</title>\n<link rel=\"stylesheet\" href=\"../css/bad.css\"></head>\n"
            + "<body style=\"width:200px;height:100px\"><p class=\"x\">Hello</p></body>\n</html>\n";
        const string css = ".x {\n  color: var(--Accent);\n  colour: red;\n}\n";
        const string htmlPath = "C:/proj/ui/bad.html";
        const string cssPath = "C:/proj/css/bad.css";
        var expected = HtmlPrototype.Translate(html, _ => css).Problems.ShouldHaveSingleItem();
        expected.File.ShouldBe("../css/bad.css");
        expected.Line.ShouldBe(3);

        var run = Generate([Text(htmlPath, html), Text(cssPath, css)]);

        var d = run.Diagnostics.ShouldHaveSingleItem();
        ShouldBeAt(d, "DIRHTML001", cssPath, expected.Line, expected.Column);
        run.Generated.ShouldBeEmpty();
    }

    [Fact]
    public void AStylesheetThatIsNotAnAdditionalFileIsDIRHTML001AtTheLinkInTheHtml()
    {
        const string html = "<!DOCTYPE html>\n<html>\n<head><title>Bad</title>\n<link rel=\"stylesheet\" href=\"missing.css\"></head>\n"
            + "<body style=\"width:200px;height:100px\"><p>Hello</p></body>\n</html>\n";
        const string path = "C:/proj/ui/bad.html";
        var expected = HtmlPrototype.Translate(html).Problems.First();

        var run = Generate([Text(path, html)]);

        var d = run.Diagnostics.First();
        ShouldBeAt(d, "DIRHTML001", path, expected.Line, expected.Column);
        d.GetMessage().ShouldContain("missing.css");
        run.Generated.ShouldBeEmpty();
    }

    [Fact]
    public void ALinkToNoScreenIsDIRHTML001AtTheLink()
    {
        const string html = "<!DOCTYPE html>\n<html>\n<head><title>Bad</title></head>\n<body style=\"width:200px;height:100px\">\n"
            + "  <section data-screen=\"A\" id=\"a\"><a href=\"#nowhere\">Go</a></section>\n</body>\n</html>\n";
        const string path = "C:/proj/ui/bad.html";
        var expected = HtmlPrototype.Translate(html).Problems.ShouldHaveSingleItem();

        var run = Generate([Text(path, html)]);

        ShouldBeAt(run.Diagnostics.ShouldHaveSingleItem(), "DIRHTML001", path, expected.Line, expected.Column);
        run.Generated.ShouldBeEmpty();
    }

    // ---- the other diagnostics ----

    private static Run GenerateBody(string body, string file = "page", string? ns = null, string? className = null)
    {
        var html = "<!DOCTYPE html>\n<html>\n<head><title>T</title></head>\n<body style=\"width:200px;height:100px\">\n"
            + body + "\n</body>\n</html>\n";
        var path = "C:/proj/ui/" + file + ".html";
        return Generate([Text(path, html)], Config("Demo", Metadata(path, ns, className)));
    }

    [Fact]
    public void ABindToTheReadOnlyTargetStateIsDIRHTML001AtTheName()
    {
        var run = GenerateBody("<input type=\"text\" name=\"target\">");

        var d = run.Diagnostics.ShouldHaveSingleItem();
        d.Id.ShouldBe("DIRHTML001");
        d.GetMessage().ShouldContain("target");
        run.Generated.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("<input type=\"text\" name=\"document\">", "Document")]
    [InlineData("<input type=\"text\" name=\"state\">", "State")]
    [InlineData("<input type=\"text\" name=\"play\">", "Play")]
    [InlineData("<input type=\"text\" name=\"prototype_json\">", "PrototypeJson")]
    [InlineData("<input type=\"text\" name=\"screens\">", "Screens")]
    [InlineData("<input type=\"text\" name=\"user_name\"><input type=\"text\" name=\"userName\">", "UserName")]
    [InlineData("<input type=\"text\" name=\"page\">", "Page")]
    [InlineData("<input type=\"text\" name=\"to_string\">", "ToString")]
    [InlineData("<input type=\"text\" name=\"dir_html_value\">", "DirHtmlValueChanged")]
    public void TwoNamesForOneMemberAreDIRHTML002(string body, string member)
    {
        var run = GenerateBody(body);

        run.Diagnostics.ShouldNotBeEmpty();
        run.Diagnostics.ShouldAllBe(d => d.Id == "DIRHTML002" && d.Severity == DiagnosticSeverity.Error);
        run.Diagnostics.First().GetMessage().ShouldContain("'" + member + "'");
        run.Diagnostics.ShouldAllBe(d => d.Location.GetLineSpan().StartLinePosition.Line >= 4);
        run.Generated.ShouldBeEmpty();
    }

    [Fact]
    public void ACallThatGivesTheClassItsNameIsDIRHTML002()
    {
        var run = GenerateBody("<button onclick=\"save\">Save</button>", className: "SaveClicked");

        var d = run.Diagnostics.ShouldHaveSingleItem();
        d.Id.ShouldBe("DIRHTML002");
        d.GetMessage().ShouldContain("SaveClicked");
    }

    [Fact]
    public void AFileNamedAsAGeneratedMemberIsDIRHTML002UntilTheClassIsRenamed()
    {
        // screens.html gives the class Screens, which would hold a nested class Screens (CS0542).
        const string path = "C:/proj/ui/screens.html";
        var clash = Generate([Text(path, Fixture("screens.html"))]);

        var d = clash.Diagnostics.ShouldHaveSingleItem();
        d.Id.ShouldBe("DIRHTML002");
        d.GetMessage().ShouldContain("'Screens'");
        clash.Generated.ShouldBeEmpty();

        var renamed = Generate([Text(path, Fixture("screens.html"))], Config("Demo", Metadata(path, className: "ScreensUi")));
        renamed.Diagnostics.ShouldBeEmpty();
        renamed.Output.GetDiagnostics(TestContext.Current.CancellationToken).Where(x => x.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    }

    [Fact]
    public void ATextAndAChangeEventThatShareANameAreDIRHTML002()
    {
        // "name" gives the property Name and the event NameChanged; a second name "name_changed" gives a property NameChanged.
        var run = GenerateBody("<input type=\"text\" name=\"name\"><input type=\"text\" name=\"name_changed\">");

        var d = run.Diagnostics.Single(x => x.Id == "DIRHTML002");
        d.GetMessage().ShouldContain("NameChanged");
        run.Generated.ShouldBeEmpty();
    }

    [Fact]
    public void AScreenIdsThatGiveOneConstantAreDIRHTML002()
    {
        var run = GenerateBody(
            "<section data-screen=\"A\" id=\"my_page\"><a href=\"#myPage\">x</a></section>"
            + "<section data-screen=\"B\" id=\"myPage\"><a href=\"#my_page\">y</a></section>");

        var d = run.Diagnostics.ShouldHaveSingleItem();
        d.Id.ShouldBe("DIRHTML002");
        d.GetMessage().ShouldContain("MyPage");
        run.Generated.ShouldBeEmpty();
    }

    [Fact]
    public void ANameBoundAsBothACheckboxAndATextInputIsDIRHTML003()
    {
        var run = GenerateBody("<label><input type=\"checkbox\" name=\"mode\"> Mode</label><input type=\"text\" name=\"mode\">");

        var d = run.Diagnostics.ShouldHaveSingleItem();
        d.Id.ShouldBe("DIRHTML003");
        d.Severity.ShouldBe(DiagnosticSeverity.Error);
        d.GetMessage().ShouldContain("'mode'");
        d.Location.GetLineSpan().StartLinePosition.Line.ShouldBe(4);
        run.Generated.ShouldBeEmpty();
    }

    [Fact]
    public void ANameBoundTwiceAsTheSameKindIsOneMemberNotAnError()
    {
        var run = GenerateBody("<input type=\"text\" name=\"mode\"><input type=\"text\" name=\"mode\">");

        run.Diagnostics.ShouldBeEmpty();
        run.Generated.ShouldHaveSingleItem();
    }

    [Fact]
    public void AFileNameThatIsNoIdentifierIsDIRHTML004()
    {
        var run = GenerateBody("<p>Hi</p>", file: "1st-page");

        var d = run.Diagnostics.ShouldHaveSingleItem();
        d.Id.ShouldBe("DIRHTML004");
        d.Severity.ShouldBe(DiagnosticSeverity.Error);
        d.Location.GetLineSpan().Path.ShouldBe("C:/proj/ui/1st-page.html");
        run.Generated.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null, "class")]
    [InlineData(null, "My Dialog")]
    [InlineData(null, "1Dialog")]
    [InlineData("Some Place", null)]
    [InlineData("a..b", null)]
    [InlineData("a.class", null)]
    public void NamespaceOrClassNameMetadataThatIsNoIdentifierIsDIRHTML004(string? ns, string? className)
    {
        var run = GenerateBody("<p>Hi</p>", ns: ns, className: className);

        var d = run.Diagnostics.ShouldHaveSingleItem();
        d.Id.ShouldBe("DIRHTML004");
        run.Generated.ShouldBeEmpty();
    }

    [Fact]
    public void AnIdThatGivesNoMemberNameIsDIRHTML004AtItsPosition()
    {
        var run = GenerateBody("<section data-screen=\"One\" id=\"1st\"><p>Hi</p></section>");

        var d = run.Diagnostics.ShouldHaveSingleItem();
        d.Id.ShouldBe("DIRHTML004");
        d.GetMessage().ShouldContain("1st");
        d.Location.GetLineSpan().StartLinePosition.Line.ShouldBe(4);
        run.Generated.ShouldBeEmpty();
    }

    [Fact]
    public void TwoHtmlFilesThatGenerateOneTypeAreDIRHTML005AndEmitNothing()
    {
        var html = Fixture("form.html");
        var run = Generate([Text("C:/proj/a/x.html", html), Text("C:/proj/b/x.html", html), Text("C:/proj/c/y.html", html)]);

        var clashes = run.Diagnostics.Where(d => d.Id == "DIRHTML005").ToArray();
        clashes.Length.ShouldBe(2);
        clashes.Select(d => d.Location.GetLineSpan().Path).Order().ShouldBe(["C:/proj/a/x.html", "C:/proj/b/x.html"]);
        clashes.ShouldAllBe(d => d.Severity == DiagnosticSeverity.Error);
        clashes.ShouldAllBe(d => d.GetMessage().Contains("'Demo.X'"));
        run.Generated.ShouldHaveSingleItem().FilePath.ShouldEndWith("Demo.Y.g.cs");
    }

    [Fact]
    public void TwoHtmlFilesOfOneNameWithTheirOwnMetadataGenerateBothWithNoDIRHTML005()
    {
        const string a = "C:/proj/a/x.html";
        const string b = "C:/proj/b/x.html";
        const string c = "C:/proj/c/x.html";
        var html = Fixture("form.html");
        var perFile = new Dictionary<string, IReadOnlyDictionary<string, string>>();
        foreach (var meta in new[] { Metadata(a, ns: "A"), Metadata(b, ns: "B"), Metadata(c, className: "OtherX") })
        {
            foreach (var entry in meta)
            {
                perFile[entry.Key] = entry.Value;
            }
        }

        var run = Generate([Text(a, html), Text(b, html), Text(c, html)], Config("Demo", perFile));

        run.Diagnostics.ShouldBeEmpty();
        run.Generated.Select(t => t.FilePath.Substring(t.FilePath.LastIndexOfAny(['/', '\\']) + 1)).Order(StringComparer.Ordinal)
            .ShouldBe(["A.X.g.cs", "B.X.g.cs", "Demo.OtherX.g.cs"]);
        run.Output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    }

    [Fact]
    public void EveryDescriptorIsAnErrorWithADistinctDIRHTMLId()
    {
        HtmlUiDiagnostics.All.Select(d => d.Id).ShouldBe(["DIRHTML001", "DIRHTML002", "DIRHTML003", "DIRHTML004", "DIRHTML005"]);
        HtmlUiDiagnostics.All.ShouldAllBe(d => d.DefaultSeverity == DiagnosticSeverity.Error && d.IsEnabledByDefault);
    }

    // ---- incremental caching ----

    private static IEnumerable<IncrementalGeneratorRunStep> Steps(GeneratorDriver driver, string name)
        => driver.GetRunResult().Results.Single().TrackedSteps[name];

    private static void AllOutputsReused(GeneratorDriver driver, string name)
    {
        var outputs = Steps(driver, name).SelectMany(s => s.Outputs).ToArray();
        outputs.ShouldNotBeEmpty();
        outputs.ShouldAllBe(o => o.Reason == IncrementalStepRunReason.Cached || o.Reason == IncrementalStepRunReason.Unchanged,
            name + " reran: " + string.Join(", ", outputs.Select(o => o.Reason)));
    }

    private static void EveryHtmlStepReused(GeneratorDriver driver)
    {
        AllOutputsReused(driver, HtmlUiGenerator.InputsStep);
        AllOutputsReused(driver, HtmlUiGenerator.TranslateStep);
        foreach (var outputs in driver.GetRunResult().Results.Single().TrackedOutputSteps.Values)
        {
            outputs.SelectMany(s => s.Outputs).ShouldAllBe(o => o.Reason == IncrementalStepRunReason.Cached || o.Reason == IncrementalStepRunReason.Unchanged);
        }
    }

    [Fact]
    public void AnEditToAnUnrelatedCSharpFileRerunsNoHtmlStep()
    {
        var compilation = Compilation("namespace Other; public class A { }");
        var driver = NewDriver(SettingsFiles(), Config()).RunGenerators(compilation, TestContext.Current.CancellationToken);
        Steps(driver, HtmlUiGenerator.TranslateStep).SelectMany(s => s.Outputs).ShouldAllBe(o => o.Reason == IncrementalStepRunReason.New);

        var edited = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("namespace Other; public class B { }", ParseOptions, cancellationToken: TestContext.Current.CancellationToken));
        driver = driver.RunGenerators(edited, TestContext.Current.CancellationToken);

        EveryHtmlStepReused(driver);
        driver.GetRunResult().GeneratedTrees.ShouldHaveSingleItem();
    }

    [Fact]
    public void AnEditToAnUnrelatedAdditionalFileRerunsNoHtmlStep()
    {
        var notes = Text("C:/proj/notes.txt", "one");
        var other = Text("C:/proj/ui/other.css", "p { color: red; }");
        var compilation = Compilation("namespace Other; public class A { }");
        var driver = NewDriver([FixtureText("settings.html"), FixtureText("settings.css"), notes, other], Config())
            .RunGenerators(compilation, TestContext.Current.CancellationToken);

        driver = driver.ReplaceAdditionalText(notes, Text("C:/proj/notes.txt", "two")).RunGenerators(compilation, TestContext.Current.CancellationToken);
        EveryHtmlStepReused(driver);

        driver = driver.ReplaceAdditionalText(other, Text("C:/proj/ui/other.css", "p { color: blue; }")).RunGenerators(compilation, TestContext.Current.CancellationToken);
        EveryHtmlStepReused(driver);
        driver.GetRunResult().GeneratedTrees.ShouldHaveSingleItem();
    }

    [Fact]
    public void AnEditToTheHtmlRegeneratesIt()
    {
        var html = FixtureText("settings.html");
        var compilation = Compilation("namespace Other; public class A { }");
        var driver = NewDriver([html, FixtureText("settings.css")], Config()).RunGenerators(compilation, TestContext.Current.CancellationToken);
        var before = driver.GetRunResult().GeneratedTrees.Single().ToString();

        var edited = Text(html.Path, Fixture("settings.html").Replace("Reset everything", "Reset all of it"));
        driver = driver.ReplaceAdditionalText(html, edited).RunGenerators(compilation, TestContext.Current.CancellationToken);

        Steps(driver, HtmlUiGenerator.TranslateStep).SelectMany(s => s.Outputs).ShouldContain(o => o.Reason == IncrementalStepRunReason.Modified);
        var after = driver.GetRunResult().GeneratedTrees.Single().ToString();
        after.ShouldNotBe(before);
        after.ShouldContain("Reset all of it");
    }

    [Fact]
    public void AnEditToTheLinkedStylesheetRegeneratesTheHtml()
    {
        var css = FixtureText("settings.css");
        var compilation = Compilation("namespace Other; public class A { }");
        var driver = NewDriver([FixtureText("settings.html"), css], Config()).RunGenerators(compilation, TestContext.Current.CancellationToken);
        var before = driver.GetRunResult().GeneratedTrees.Single().ToString();

        driver = driver.ReplaceAdditionalText(css, Text(css.Path, Fixture("settings.css").Replace("gap: 8px", "gap: 12px")))
            .RunGenerators(compilation, TestContext.Current.CancellationToken);

        driver.GetRunResult().GeneratedTrees.Single().ToString().ShouldNotBe(before);
    }

    // ---- typed binds of the controls (#374) ----

    private const string ControlsPage = """
        <!DOCTYPE html>
        <html>
        <head><title>Page</title></head>
        <body style="width:360px;height:260px">
          <div style="display:flex;flex-direction:column;gap:8px;padding:8px">
            <select name="flavor"><option>Vanilla</option><option>Mint</option></select>
            <input type="range" name="level" min="0" max="10">
            <div role="radiogroup"><label><input type="radio" name="size"> Small</label><label><input type="radio" name="size"> Large</label></div>
            <label><input type="checkbox" role="switch" name="airplane"> Airplane</label>
          </div>
        </body>
        </html>
        """;

    private const string ControlsHarness = """
        using DIR.Lib;
        using SharpAstro.Raster;
        using DIR.Lib.Prototyping;

        namespace Harness;

        public sealed class Probe : DIR.Lib.Tests.IControlsProbe
        {
            private readonly Demo.Page _ui = new();

            public Probe()
            {
                _ui.FlavorChanged += () => FlavorChanges++;
                _ui.LevelChanged += () => LevelChanges++;
                _ui.SizeChanged += () => SizeChanges++;
                _ui.AirplaneChanged += () => AirplaneChanges++;
            }

            public PrototypePlayer<RgbaImage> Play(Renderer<RgbaImage> renderer, UiTheme theme) => _ui.Play(renderer, theme, "stub.ttf");

            public PrototypeState State => _ui.State;

            public string Flavor { get => _ui.Flavor; set => _ui.Flavor = value; }

            public double Level { get => _ui.Level; set => _ui.Level = value; }

            public string Size { get => _ui.Size; set => _ui.Size = value; }

            public bool Airplane { get => _ui.Airplane; set => _ui.Airplane = value; }

            public int FlavorChanges { get; private set; }

            public int LevelChanges { get; private set; }

            public int SizeChanges { get; private set; }

            public int AirplaneChanges { get; private set; }
        }
        """;

    private static Run GenerateControls()
        => Generate([Text("C:/proj/ui/page.html", ControlsPage)], sources: ControlsHarness);

    [Fact]
    public void ASelectARangeAndARadioGroupGenerateStringDoubleAndStringPropertiesThatCompile()
    {
        var run = GenerateControls();

        run.Diagnostics.ShouldBeEmpty();
        var source = run.Source("Demo.Page.g.cs");
        source.ShouldContain("public string Flavor", Case.Sensitive);
        source.ShouldContain("public double Level", Case.Sensitive);
        source.ShouldContain("public string Size", Case.Sensitive);
        source.ShouldContain("public bool Airplane", Case.Sensitive);
        source.ShouldContain("State.GetNumber(\"level\")", Case.Sensitive);
        run.Output.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity >= DiagnosticSeverity.Warning).ShouldBeEmpty();
        using var image = new MemoryStream();
        run.Output.Emit(image, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
    }

    [Fact]
    public void TheControlPropertiesReadAndWriteTheStateAndRaiseTheirChangedEvents()
    {
        var (probe, context) = LoadControlsProbe(GenerateControls());
        try
        {
            probe.Flavor.ShouldBe("");
            probe.Flavor = "Mint";
            probe.State.Get("flavor").ShouldBe("Mint");
            probe.FlavorChanges.ShouldBe(1);

            probe.Level.ShouldBe(0);
            probe.Level = 4.5;
            probe.State.GetNumber("level").ShouldBe(4.5);
            probe.LevelChanges.ShouldBe(1);
            probe.State.Set("level", 7d);
            probe.Level.ShouldBe(7);
            probe.LevelChanges.ShouldBe(2);

            probe.Size = "Large";
            probe.State.Get("size").ShouldBe("Large");
            probe.SizeChanges.ShouldBe(1);

            probe.Airplane = true;
            probe.State.GetBool("airplane").ShouldBeTrue();
            probe.AirplaneChanges.ShouldBe(1);
            probe.FlavorChanges.ShouldBe(1);
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void PressesRoutedThroughTheInputRouterChangeTheChoiceAndSwitchProperties()
    {
        var (probe, context) = LoadControlsProbe(GenerateControls());
        try
        {
            var rig = new Rig(probe.Play(new DeclarationStubRenderer(360, 260), PrototypeKit.Theme));

            rig.Press(h => h is HitResult.ButtonHit { Action: "dropdown:flavor" });
            rig.Press(h => h is HitResult.ButtonHit { Action: "option:flavor=Mint" });
            probe.Flavor.ShouldBe("Mint");
            probe.FlavorChanges.ShouldBe(1);

            rig.Press(h => h is HitResult.ButtonHit { Action: "Large" });
            probe.Size.ShouldBe("Large");
            probe.SizeChanges.ShouldBe(1);

            rig.Press(h => h is HitResult.ButtonHit { Action: "Airplane" });
            probe.Airplane.ShouldBeTrue();
            probe.AirplaneChanges.ShouldBe(1);
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void ANameBoundAsARangeAndATextInputIsDIRHTML003AtTheSecondName()
    {
        var run = GenerateBody("<input type=\"range\" name=\"level\">\n<input type=\"text\" name=\"level\">");

        var d = run.Diagnostics.ShouldHaveSingleItem();
        d.Id.ShouldBe("DIRHTML003");
        d.Severity.ShouldBe(DiagnosticSeverity.Error);
        d.GetMessage().ShouldContain("'level'");
        d.GetMessage().ShouldContain("range input");
        d.GetMessage().ShouldContain("text input");
        d.Location.GetLineSpan().StartLinePosition.Line.ShouldBe(5);
        run.Generated.ShouldBeEmpty();
    }

    [Fact]
    public void ASwitchAndACheckboxShareAFlagAndATextInputASelectAndARadioGroupShareAString()
    {
        GenerateBody("<label><input type=\"checkbox\" name=\"m\"> A</label><label><input type=\"checkbox\" role=\"switch\" name=\"m\"> B</label>")
            .Diagnostics.ShouldBeEmpty();
        GenerateBody("<input type=\"text\" name=\"m\"><select name=\"m\"><option>A</option></select>"
            + "<div role=\"radiogroup\"><label><input type=\"radio\" name=\"m\"> A</label></div>").Diagnostics.ShouldBeEmpty();
        GenerateBody("<select name=\"m\"><option>A</option></select><label><input type=\"checkbox\" role=\"switch\" name=\"m\"> B</label>")
            .Diagnostics.ShouldHaveSingleItem().Id.ShouldBe("DIRHTML003");
    }

    private static (IControlsProbe Probe, AssemblyLoadContext Context) LoadControlsProbe(Run run)
    {
        using var image = new MemoryStream();
        var emitted = run.Output.Emit(image, cancellationToken: TestContext.Current.CancellationToken);
        emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        emitted.Success.ShouldBeTrue();
        image.Position = 0;
        var context = new AssemblyLoadContext(null, isCollectible: true);
        var assembly = context.LoadFromStream(image);
        var probe = (IControlsProbe)Activator.CreateInstance(assembly.GetType("Harness.Probe", throwOnError: true)!)!;
        return (probe, context);
    }
}
