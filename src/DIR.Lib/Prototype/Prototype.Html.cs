using System.Collections.Immutable;
using DIR.Lib.Html;

namespace DIR.Lib.Prototyping;

public static partial class Prototype
{
    /// <summary>
    /// Loads a document written as HTML and CSS (the subset of <c>html-for-ui.md</c>): translates it to the prototype
    /// JSON and loads that, so the result is what <see cref="Load"/> returns. Every problem, the translator's and the
    /// loader's, carries the <see cref="PrototypeProblem.Line"/> and <see cref="PrototypeProblem.Column"/> it came from
    /// in the HTML (and <see cref="PrototypeProblem.File"/> when it is in a linked stylesheet).
    /// </summary>
    /// <param name="html">The HTML document.</param>
    /// <param name="stylesheet">Gives the text of a linked stylesheet by its href, or null when there is none.</param>
    public static PrototypeLoadResult LoadHtml(string html, Func<string, string?>? stylesheet = null)
    {
        var translation = HtmlPrototype.Translate(html, stylesheet);
        if (translation.Json is null || translation.Problems.Count > 0)
        {
            var list = ImmutableArray.CreateBuilder<PrototypeProblem>();
            foreach (var p in translation.Problems)
            {
                list.Add(new PrototypeProblem { Path = "$", Message = p.Message, Line = p.Line, Column = p.Column, File = p.File });
            }

            if (list.Count == 0)
            {
                list.Add(new PrototypeProblem { Path = "$", Message = "the HTML could not be translated" });
            }

            return new PrototypeLoadResult { Problems = list.ToImmutable() };
        }

        var loaded = Load(translation.Json);
        if (loaded.IsValid)
        {
            return loaded;
        }

        var placed = ImmutableArray.CreateBuilder<PrototypeProblem>(loaded.Problems.Length);
        foreach (var p in loaded.Problems)
        {
            placed.Add(translation.TryGetSource(p.Path, out var at)
                ? p with { Line = at.Line, Column = at.Column, File = at.File }
                : p);
        }

        return new PrototypeLoadResult { Problems = placed.ToImmutable() };
    }
}
