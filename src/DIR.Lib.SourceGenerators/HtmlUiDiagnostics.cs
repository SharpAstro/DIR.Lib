using Microsoft.CodeAnalysis;

namespace DIR.Lib.SourceGenerators;

/// <summary>
/// The diagnostics <see cref="HtmlUiGenerator"/> reports, all errors: a file with an error emits no source. One
/// class so the documentation test can read every id and its meaning from one place.
/// </summary>
internal static class HtmlUiDiagnostics
{
    private const string Category = "DIR.Lib.Html";

    /// <summary>A translation problem: an element, attribute or CSS property outside the supported subset, a link to no screen, a duplicate id. Placed at the HTML (or the linked stylesheet) line and column.</summary>
    public static readonly DiagnosticDescriptor TranslationProblem = Error(
        "DIRHTML001", "HTML cannot be translated to a UI prototype", "{0}");

    /// <summary>Two generated members with one name, including the fixed members and the class itself.</summary>
    public static readonly DiagnosticDescriptor DuplicateMember = Error(
        "DIRHTML002", "Two names generate one member", "{0}");

    /// <summary>One state name bound by controls of different C# types: a flag (checkbox, switch), a number (range) or a string (text input, select, radio group).</summary>
    public static readonly DiagnosticDescriptor ConflictingBind = Error(
        "DIRHTML003", "A name is bound by controls of different types", "{0}");

    /// <summary>A file name, Namespace or ClassName metadata, or an id that is no C# identifier once turned into a member name.</summary>
    public static readonly DiagnosticDescriptor NotAnIdentifier = Error(
        "DIRHTML004", "Name is not a C# identifier", "{0}");

    /// <summary>Two HTML files that would be generated under one hint name.</summary>
    public static readonly DiagnosticDescriptor DuplicateHintName = Error(
        "DIRHTML005", "Two HTML files generate one type", "{0}");

    /// <summary>Every descriptor, in id order.</summary>
    public static readonly DiagnosticDescriptor[] All =
    {
        TranslationProblem, DuplicateMember, ConflictingBind, NotAnIdentifier, DuplicateHintName,
    };

    /// <summary>The descriptor for <paramref name="id"/>.</summary>
    public static DiagnosticDescriptor ById(string id)
    {
        foreach (var d in All)
        {
            if (d.Id == id)
            {
                return d;
            }
        }

        return TranslationProblem;
    }

    private static DiagnosticDescriptor Error(string id, string title, string format)
        => new(id, title, format, Category, DiagnosticSeverity.Error, isEnabledByDefault: true);
}
