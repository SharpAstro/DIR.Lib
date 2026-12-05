using DIR.Lib.Html;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace DIR.Lib.SourceGenerators;

/// <summary>
/// Generates a typed class for every <c>*.html</c> AdditionalFile (#370): the HTML is translated to prototype JSON
/// with <c>DIR.Lib.Html</c> at build time, and the class holds that JSON, plays it as a <c>PrototypePlayer</c>,
/// raises a <c>&lt;Name&gt;Clicked</c> event for each <c>call:</c>, and exposes a typed property per bound state
/// name. Every translation problem is a <c>DIRHTML001</c> error at the HTML (or linked stylesheet) line and column,
/// so a page that builds can be loaded at run time.
/// <para>
/// Inert without <c>*.html</c> AdditionalFiles. The class name is the PascalCase of the file name and the namespace is
/// the project's root namespace; the AdditionalFiles metadata <c>Namespace</c> and <c>ClassName</c> override both.
/// </para>
/// </summary>
[Generator]
public sealed class HtmlUiGenerator : IIncrementalGenerator
{
    /// <summary>The tracking name of the step that reads a file and its options (read by the caching test).</summary>
    internal const string InputsStep = "HtmlInputs";

    /// <summary>The tracking name of the step that translates one file and builds its source (read by the caching test).</summary>
    internal const string TranslateStep = "HtmlTranslate";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Every stylesheet, as one value-equatable array: a linked sheet is found among these by its path.
        var sheets = context.AdditionalTextsProvider
            .Where(static t => HasExtension(t.Path, ".css"))
            .Select(static (t, ct) => new CssInput(t.Path, t.GetText(ct)?.ToString() ?? ""))
            .Collect()
            .Select(static (all, _) => new EquatableArray<CssInput>(all))
            .WithTrackingName("CssInputs");

        var inputs = context.AdditionalTextsProvider
            .Where(static t => HasExtension(t.Path, ".html"))
            .Combine(context.AnalyzerConfigOptionsProvider)
            .Select(static (pair, ct) =>
            {
                var (text, options) = pair;
                var perFile = options.GetOptions(text);
                perFile.TryGetValue("build_metadata.AdditionalFiles.Namespace", out var ns);
                perFile.TryGetValue("build_metadata.AdditionalFiles.ClassName", out var className);
                options.GlobalOptions.TryGetValue("build_property.RootNamespace", out var root);
                return new HtmlInput(text.Path, text.GetText(ct)?.ToString() ?? "", Clean(ns), Clean(className), Clean(root));
            })
            .WithTrackingName(InputsStep);

        var models = inputs
            .Combine(sheets)
            .Select(static (pair, ct) => Translate(pair.Left, pair.Right))
            .WithTrackingName(TranslateStep);

        context.RegisterSourceOutput(
            models.Collect(),
            static (spc, all) => Emit(spc, all));
    }

    private static string? Clean(string? value)
        => value is null || value.Trim().Length == 0 ? null : value.Trim();

    private static bool HasExtension(string path, string extension)
        => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

    private static void Emit(SourceProductionContext spc, System.Collections.Immutable.ImmutableArray<HtmlModel> all)
    {
        // The hint name is the generated type's full name, so two files clash exactly when they would emit one type
        // (two files of one name in different folders with their own Namespace or ClassName metadata do not). Two
        // files under one hint name cannot both be added, and which one "wins" would depend on the order the compiler
        // lists the files in: report both and emit neither.
        var byHint = new Dictionary<string, List<HtmlModel>>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in all)
        {
            if (!byHint.TryGetValue(m.HintName, out var list))
            {
                byHint[m.HintName] = list = new List<HtmlModel>();
            }

            list.Add(m);
        }

        foreach (var m in all)
        {
            foreach (var d in m.Diagnostics)
            {
                spc.ReportDiagnostic(d.ToDiagnostic());
            }

            if (byHint[m.HintName].Count > 1)
            {
                var others = new List<string>();
                foreach (var o in byHint[m.HintName])
                {
                    if (!ReferenceEquals(o, m))
                    {
                        others.Add(o.Path);
                    }
                }

                spc.ReportDiagnostic(new DiagModel(HtmlUiDiagnostics.DuplicateHintName.Id,
                    "'" + m.Path + "' and '" + string.Join("', '", others) + "' would both generate the type '" + m.TypeName
                    + "'; rename one of the HTML files or give one its own Namespace or ClassName metadata", m.Path, 0, 0).ToDiagnostic());
                continue;
            }

            if (m.Source is not null && m.Diagnostics.Length == 0)
            {
                spc.AddSource(m.HintName, SourceText.From(m.Source, Encoding.UTF8));
            }
        }
    }

    private static HtmlModel Translate(HtmlInput input, EquatableArray<CssInput> sheets)
    {
        var file = FileNameWithoutExtension(input.Path);
        var diags = new List<DiagModel>();

        var className = input.ClassName;
        if (className is null)
        {
            className = Pascal(file);
            if (!IsIdentifier(className))
            {
                diags.Add(new DiagModel(HtmlUiDiagnostics.NotAnIdentifier.Id,
                    "The file name '" + file + "' gives the class name '" + className
                    + "', which is no C# identifier; rename the file or set the ClassName metadata", input.Path, 0, 0));
            }
        }
        else if (!IsIdentifier(className))
        {
            diags.Add(new DiagModel(HtmlUiDiagnostics.NotAnIdentifier.Id,
                "The ClassName metadata '" + className + "' is no C# identifier", input.Path, 0, 0));
        }

        string? ns;
        if (input.Namespace is not null)
        {
            ns = input.Namespace;
            if (!IsNamespace(ns))
            {
                diags.Add(new DiagModel(HtmlUiDiagnostics.NotAnIdentifier.Id,
                    "The Namespace metadata '" + ns + "' is no C# namespace", input.Path, 0, 0));
            }
        }
        else
        {
            ns = input.RootNamespace is null ? null : SanitizeNamespace(input.RootNamespace);
        }

        var typeName = ns is null ? className : ns + "." + className;
        var hintName = HintNameOf(typeName);

        var htmlDir = DirectoryOf(input.Path);
        var cssByPath = new Dictionary<string, CssInput>(StringComparer.Ordinal);
        foreach (var s in sheets)
        {
            cssByPath[Normalize(s.Path)] = s;
        }

        CssInput? Resolve(string href)
        {
            var key = Normalize(htmlDir + "/" + href);
            if (cssByPath.TryGetValue(key, out var found))
            {
                return found;
            }

            foreach (var s in sheets)
            {
                if (string.Equals(Normalize(s.Path), key, StringComparison.OrdinalIgnoreCase))
                {
                    return s;
                }
            }

            return null;
        }

        var translation = HtmlPrototype.Translate(input.Text, href => Resolve(href)?.Text);

        foreach (var p in translation.Problems)
        {
            var path = input.Path;
            if (p.File is not null && Resolve(p.File) is { } css)
            {
                path = css.Path;
            }

            diags.Add(new DiagModel(HtmlUiDiagnostics.TranslationProblem.Id, p.Message, path, p.Line, p.Column));
        }

        if (diags.Count == 0 && translation.Json is not null)
        {
            CheckNames(input.Path, className, translation, diags);
        }

        string? source = null;
        if (diags.Count == 0 && translation.Json is not null)
        {
            source = HtmlUiEmitter.Build(file, ns, className, translation);
        }

        return new HtmlModel(input.Path, typeName, hintName, source, new EquatableArray<DiagModel>(diags));
    }

    // The names the generated members take, checked against each other and the fixed members before any source is built.
    private static void CheckNames(string path, string className, HtmlTranslation translation, List<DiagModel> diags)
    {
        var members = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["PrototypeJson"] = "the generated PrototypeJson constant",
            ["Document"] = "the generated Document property",
            ["Screens"] = "the generated Screens class",
            ["State"] = "the generated State property",
            ["Play"] = "the generated Play method",
            ["DirHtmlCalled"] = "the generated private DirHtmlCalled method",
            ["DirHtmlValueChanged"] = "the generated private DirHtmlValueChanged method",
            ["LoadDirHtmlDocument"] = "the generated private LoadDirHtmlDocument method",
            ["s_dirHtmlDocument"] = "the generated private s_dirHtmlDocument field",
            ["_dirHtmlState"] = "the generated private _dirHtmlState field",
            ["Equals"] = "object.Equals",
            ["GetHashCode"] = "object.GetHashCode",
            ["GetType"] = "object.GetType",
            ["ToString"] = "object.ToString",
            ["MemberwiseClone"] = "object.MemberwiseClone",
            ["Finalize"] = "object.Finalize",
            ["ReferenceEquals"] = "object.ReferenceEquals",
        };

        void Claim(string name, string what, HtmlSourcePosition pos, Dictionary<string, string> scope)
        {
            if (!IsIdentifier(name))
            {
                diags.Add(Located(HtmlUiDiagnostics.NotAnIdentifier.Id, path, pos,
                    what + " gives the member name '" + name + "', which is no C# identifier"));
            }
            else if (scope.TryGetValue(name, out var other))
            {
                diags.Add(Located(HtmlUiDiagnostics.DuplicateMember.Id, path, pos,
                    what + " gives the member name '" + name + "', which " + other + " already has"));
            }
            else
            {
                scope[name] = what;
            }
        }

        // A member cannot take the name of its own class (CS0542), so the class is claimed like any other name.
        Claim(className, "The class", default, members);

        var screens = new Dictionary<string, string>(StringComparer.Ordinal) { ["Screens"] = "the Screens class" };
        foreach (var s in translation.Screens)
        {
            Claim(Pascal(s.Id), "The screen '" + s.Id + "'", s.Position, screens);
        }

        foreach (var c in translation.Calls)
        {
            Claim(Pascal(c.Name) + "Clicked", "The call '" + c.Name + "'", c.Position, members);
        }

        var bound = new Dictionary<string, HtmlBindKind>(StringComparer.Ordinal);
        foreach (var b in translation.Binds)
        {
            if (bound.TryGetValue(b.Name, out var kind))
            {
                if (TypeWord(kind) != TypeWord(b.Kind))
                {
                    diags.Add(Located(HtmlUiDiagnostics.ConflictingBind.Id, path, b.Position,
                        "The name '" + b.Name + "' is bound by " + Article(ControlWord(kind)) + " (" + Article(TypeWord(kind)) + ") and by "
                        + Article(ControlWord(b.Kind)) + " (" + Article(TypeWord(b.Kind)) + "); a bound name has one type"));
                }

                continue;
            }

            bound[b.Name] = b.Kind;
            var what = "The bound name '" + b.Name + "'";
            Claim(Pascal(b.Name), what, b.Position, members);
            Claim(Pascal(b.Name) + "Changed", what, b.Position, members);
        }
    }

    /// <summary>True for a kind held as a flag: a checkbox and a switch.</summary>
    internal static bool IsFlag(HtmlBindKind kind) => kind == HtmlBindKind.Checkbox || kind == HtmlBindKind.Switch;

    /// <summary>The C# type word of a bind kind: flag (bool), number (double) or string.</summary>
    private static string TypeWord(HtmlBindKind kind) => IsFlag(kind) ? "flag" : kind == HtmlBindKind.Number ? "number" : "string";

    /// <summary>What the property holds, for its doc comment.</summary>
    internal static string ValueWord(HtmlBindKind kind) => kind switch
    {
        HtmlBindKind.Checkbox or HtmlBindKind.Switch => "flag",
        HtmlBindKind.Number => "number",
        HtmlBindKind.Choice => "chosen option",
        _ => "text",
    };

    /// <summary>The control a bind kind comes from, for messages and doc comments.</summary>
    internal static string ControlWord(HtmlBindKind kind) => kind switch
    {
        HtmlBindKind.Checkbox => "checkbox",
        HtmlBindKind.Switch => "switch",
        HtmlBindKind.Number => "range input",
        HtmlBindKind.Choice => "select or radio group",
        _ => "text input",
    };

    private static string Article(string word) => (word[0] == 'a' || word[0] == 'e' || word[0] == 'i' || word[0] == 'o' || word[0] == 'u' ? "an " : "a ") + word;

    private static DiagModel Located(string id, string path, HtmlSourcePosition pos, string message)
        => new(id, message, path, pos.Line, pos.Column);

    /// <summary>The PascalCase of an id or file name: split at every character that is not a letter or digit, first letter of each part up.</summary>
    internal static string Pascal(string name)
    {
        var sb = new StringBuilder(name.Length);
        var up = true;
        foreach (var ch in name)
        {
            if (!char.IsLetterOrDigit(ch))
            {
                up = true;
                continue;
            }

            sb.Append(up ? char.ToUpperInvariant(ch) : ch);
            up = false;
        }

        return sb.ToString();
    }

    private static bool IsIdentifier(string name)
        => name.Length > 0 && SyntaxFacts.IsValidIdentifier(name) && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None;

    private static bool IsNamespace(string name)
    {
        foreach (var part in name.Split('.'))
        {
            if (!IsIdentifier(part))
            {
                return false;
            }
        }

        return true;
    }

    // The SDK hands RootNamespace over as the project wrote it, so a hyphen or a leading digit reaches here; make each part a name.
    // The type's full name as a hint name: the verbatim '@' of a keyword dropped, and any character a hint name may
    // not hold (an invalid metadata value still gets a model, so its diagnostics can be reported) made '_'.
    private static string HintNameOf(string typeName)
    {
        var sb = new StringBuilder(typeName.Length + 5);
        foreach (var ch in typeName)
        {
            if (ch != '@')
            {
                sb.Append(char.IsLetterOrDigit(ch) || ch == '_' || ch == '.' ? ch : '_');
            }
        }

        return sb.Append(".g.cs").ToString();
    }

    private static string SanitizeNamespace(string root)
    {
        var parts = root.Split('.');
        for (var i = 0; i < parts.Length; i++)
        {
            var sb = new StringBuilder();
            foreach (var ch in parts[i].Trim())
            {
                sb.Append(char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_');
            }

            if (sb.Length == 0 || char.IsDigit(sb[0]))
            {
                sb.Insert(0, '_');
            }

            var part = sb.ToString();
            parts[i] = SyntaxFacts.GetKeywordKind(part) == SyntaxKind.None ? part : "@" + part;
        }

        return string.Join(".", parts);
    }

    private static string FileNameWithoutExtension(string path)
    {
        var slash = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
        var name = path.Substring(slash + 1);
        var dot = name.LastIndexOf('.');
        return dot > 0 ? name.Substring(0, dot) : name;
    }

    private static string DirectoryOf(string path)
    {
        var slash = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
        return slash < 0 ? "" : path.Substring(0, slash);
    }

    // Path normalisation by hand: slashes one way, "." and ".." resolved, no use of the current directory.
    internal static string Normalize(string path)
    {
        var stack = new List<string>();
        foreach (var part in path.Replace('\\', '/').Split('/'))
        {
            if (part.Length == 0)
            {
                if (stack.Count == 0)
                {
                    stack.Add("");
                }

                continue;
            }

            if (part == ".")
            {
                continue;
            }

            if (part == "..")
            {
                var last = stack.Count == 0 ? null : stack[stack.Count - 1];
                if (last is not null && last != ".." && last.Length > 0 && !last.EndsWith(":", StringComparison.Ordinal))
                {
                    stack.RemoveAt(stack.Count - 1);
                    continue;
                }

                if (last is not null && last.Length == 0)
                {
                    continue; // ".." at the root stays at the root
                }
            }

            stack.Add(part);
        }

        return string.Join("/", stack);
    }

    internal readonly record struct CssInput(string Path, string Text);

    internal readonly record struct HtmlInput(string Path, string Text, string? Namespace, string? ClassName, string? RootNamespace);

    /// <summary>One diagnostic as plain data: <c>Line</c> and <c>Column</c> are 1-based as <c>HtmlProblem</c> reports them, 0 for the start of the file.</summary>
    internal readonly record struct DiagModel(string Id, string Message, string Path, int Line, int Column)
    {
        public Diagnostic ToDiagnostic()
        {
            var line = Math.Max(0, Line - 1);
            var column = Math.Max(0, Column - 1);
            var location = Location.Create(Path, default, new LinePositionSpan(new LinePosition(line, column), new LinePosition(line, column)));
            return Diagnostic.Create(HtmlUiDiagnostics.ById(Id), location, Message);
        }
    }

    /// <summary>What one HTML file became: its source (null when there is an error) and its diagnostics.</summary>
    internal sealed record HtmlModel(string Path, string TypeName, string HintName, string? Source, EquatableArray<DiagModel> Diagnostics);
}
