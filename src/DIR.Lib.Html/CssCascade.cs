using System;
using System.Collections.Generic;
using System.Linq;

namespace DIR.Lib.Html
{
    /// <summary>The cascade over an element tree: style elements and linked sheets in document order, then specificity, then
    /// source order, then the style attribute last; color, font-size, font-weight, font-family and text-align inherit.</summary>
    internal static class CssCascade
    {
        private sealed class Candidate
        {
            public Candidate(int specificity, int order, CssDeclaration declaration)
            {
                Specificity = specificity;
                Order = order;
                Declaration = declaration;
            }

            public int Specificity { get; }

            public int Order { get; }

            public CssDeclaration Declaration { get; }

            public bool Universal { get; init; }
        }

        public static void Apply(HtmlElement root, Func<string, string?>? loadSheet, List<HtmlProblem> problems)
        {
            var rules = new List<CssRule>();
            foreach (var el in root.Descendants())
            {
                List<CssRule>? sheet = null;
                if (el.Name == "style")
                {
                    var first = el.Children.OfType<HtmlText>().FirstOrDefault();
                    if (first != null)
                    {
                        var text = string.Concat(el.Children.OfType<HtmlText>().Select(t => t.Text));
                        sheet = CssParser.ParseStylesheet(text, first.Pos, problems);
                    }
                }
                else if (el.Name == "link" && IsStylesheetLink(el))
                {
                    var href = el.Attr("href")?.Value;
                    if (string.IsNullOrEmpty(href))
                    {
                        problems.Add(el.Pos.Problem("link", "link rel=stylesheet has no href"));
                    }
                    else
                    {
                        var css = loadSheet?.Invoke(href!);
                        if (css == null)
                        {
                            problems.Add(el.Pos.Problem(href!, "stylesheet '" + href + "' could not be loaded" + (loadSheet == null ? " (no loader given)" : "")));
                        }
                        else
                        {
                            sheet = CssParser.ParseStylesheet(css, new Loc(href, 1, 1), problems);
                        }
                    }
                }

                if (sheet != null)
                {
                    foreach (var rule in sheet)
                    {
                        rule.Order = rules.Count;
                        rules.Add(rule);
                    }
                }
            }

            foreach (var child in root.Children.OfType<HtmlElement>())
            {
                Resolve(child, null, rules, problems);
            }
        }

        private static bool IsStylesheetLink(HtmlElement link)
        {
            var rel = link.Attr("rel")?.Value;
            return rel != null && rel.Split(' ', '\t', '\n', '\r').Any(r => r.Equals("stylesheet", StringComparison.OrdinalIgnoreCase));
        }

        private static void Resolve(HtmlElement el, HtmlElement? parent, List<CssRule> rules, List<HtmlProblem> problems)
        {
            var normal = new List<Candidate>();
            var hover = new List<Candidate>();
            foreach (var rule in rules)
            {
                foreach (var sel in rule.Selectors)
                {
                    if (!Matches(el, sel, sel.Parts.Count - 1))
                    {
                        continue;
                    }

                    var list = sel.Hover ? hover : normal;
                    var subject = sel.Parts[sel.Parts.Count - 1];
                    // Only a selector that is just `*` is a reset that lands on every element; `.x *` is scoped and says something.
                    var universal = sel.Parts.Count == 1 && subject.Tag == null && subject.Id == null && subject.Classes.Count == 0;
                    foreach (var d in rule.Declarations)
                    {
                        list.Add(new Candidate(sel.Specificity, rule.Order, d) { Universal = universal });
                    }
                }
            }

            var style = new Dictionary<string, StyleValue>();
            foreach (var c in normal.OrderBy(c => c.Specificity).ThenBy(c => c.Order))
            {
                style[c.Declaration.Name] = new StyleValue(c.Declaration.Value, c.Declaration.Pos, c.Declaration.ValuePos, false) { Universal = c.Universal };
            }

            var attr = el.Attr("style");
            if (attr != null && attr.HasValue)
            {
                foreach (var d in CssParser.ParseDeclarations(attr.Value, attr.ValuePos, problems))
                {
                    style[d.Name] = new StyleValue(d.Value, d.Pos, d.ValuePos, false);
                }
            }

            if (parent != null)
            {
                foreach (var name in CssProperties.Inherited)
                {
                    if (!style.ContainsKey(name) && parent.Style.TryGetValue(name, out var inherited))
                    {
                        style[name] = new StyleValue(inherited.Text, inherited.Pos, inherited.ValuePos, true);
                    }
                }
            }

            var hoverStyle = new Dictionary<string, StyleValue>();
            foreach (var c in hover.OrderBy(c => c.Specificity).ThenBy(c => c.Order))
            {
                hoverStyle[c.Declaration.Name] = new StyleValue(c.Declaration.Value, c.Declaration.Pos, c.Declaration.ValuePos, false) { Universal = c.Universal };
            }

            el.Style = style;
            el.HoverStyle = hoverStyle;
            foreach (var child in el.Children.OfType<HtmlElement>())
            {
                Resolve(child, el, rules, problems);
            }
        }

        private static bool Matches(HtmlElement el, CssSelector sel, int index)
        {
            var part = sel.Parts[index];
            if (part.Tag != null && part.Tag != el.Name)
            {
                return false;
            }

            if (part.Id != null && part.Id != el.Id)
            {
                return false;
            }

            foreach (var cls in part.Classes)
            {
                if (Array.IndexOf(el.Classes, cls) < 0)
                {
                    return false;
                }
            }

            if (index == 0)
            {
                return true;
            }

            if (sel.Combinators[index] == '>')
            {
                return el.Parent != null && el.Parent.Name != "#document" && Matches(el.Parent, sel, index - 1);
            }

            for (var a = el.Parent; a != null && a.Name != "#document"; a = a.Parent)
            {
                if (Matches(a, sel, index - 1))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
