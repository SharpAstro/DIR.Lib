using System;
using System.Collections.Generic;

namespace DIR.Lib.Html
{
    internal abstract class HtmlNode
    {
        public HtmlElement? Parent { get; internal set; }
    }

    internal sealed class HtmlText : HtmlNode
    {
        public HtmlText(string text, Loc pos)
        {
            Text = text;
            Pos = pos;
        }

        public string Text { get; }

        public Loc Pos { get; }
    }

    internal sealed class HtmlElement : HtmlNode
    {
        private static readonly string[] NoClasses = new string[0];

        public HtmlElement(string name, Loc pos, List<HtmlAttribute> attributes)
        {
            Name = name;
            Pos = pos;
            Attributes = attributes;
            Id = Attr("id")?.Value;
            var cls = Attr("class")?.Value;
            Classes = string.IsNullOrWhiteSpace(cls) ? NoClasses : cls!.Split(new[] { ' ', '\t', '\n', '\r', '\f' }, StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>Lower-case name; "#document" for the root.</summary>
        public string Name { get; }

        public Loc Pos { get; }

        public List<HtmlAttribute> Attributes { get; }

        public List<HtmlNode> Children { get; } = new List<HtmlNode>();

        public string? Id { get; }

        public string[] Classes { get; }

        /// <summary>Each property's value text and the declaration that set it (or the one it inherited from), after the cascade.</summary>
        public Dictionary<string, StyleValue> Style { get; internal set; } = new Dictionary<string, StyleValue>();

        /// <summary>The :hover declarations that apply to this element, cascaded among themselves, never inherited.</summary>
        public Dictionary<string, StyleValue> HoverStyle { get; internal set; } = new Dictionary<string, StyleValue>();

        public HtmlAttribute? Attr(string name)
        {
            foreach (var a in Attributes)
            {
                if (a.Name == name)
                {
                    return a;
                }
            }

            return null;
        }

        public IEnumerable<HtmlElement> Descendants()
        {
            foreach (var child in Children)
            {
                if (child is HtmlElement e)
                {
                    yield return e;
                    foreach (var d in e.Descendants())
                    {
                        yield return d;
                    }
                }
            }
        }
    }

    /// <summary>A property's value as written and where it was declared. Inherited is true when the element took it from an ancestor.</summary>
    internal readonly record struct StyleValue(string Text, Loc Pos, Loc ValuePos, bool Inherited)
    {
        /// <summary>True when the winning declaration came from a rule whose selector is the bare universal selector `*` alone (a reset),
        /// which lands on every element, so it says nothing about what was written for this one.</summary>
        public bool Universal { get; init; }
    }

    /// <summary>A parsed document: the element tree, styled by the cascade, and every problem found on the way.</summary>
    internal sealed class HtmlDocument
    {
        private HtmlDocument(HtmlElement root, List<HtmlProblem> problems)
        {
            Root = root;
            Problems = problems;
        }

        /// <summary>A synthetic "#document" element holding the top-level nodes.</summary>
        public HtmlElement Root { get; }

        public List<HtmlProblem> Problems { get; }

        /// <summary>Parses the markup only, no styles.</summary>
        public static HtmlDocument Parse(string html)
        {
            var problems = new List<HtmlProblem>();
            return new HtmlDocument(HtmlParser.Parse(html, problems), problems);
        }

        /// <summary>Parses the markup and runs the cascade. <paramref name="stylesheet"/> returns the text of a linked sheet by its href.</summary>
        public static HtmlDocument Load(string html, Func<string, string?>? stylesheet = null)
        {
            var doc = Parse(html);
            CssCascade.Apply(doc.Root, stylesheet, doc.Problems);
            return doc;
        }
    }

    internal static class HtmlParser
    {
        public static HtmlElement Parse(string html, List<HtmlProblem> problems)
        {
            var root = new HtmlElement("#document", new Loc(null, 1, 1), new List<HtmlAttribute>());
            var stack = new List<HtmlElement> { root };
            foreach (var t in HtmlTokenizer.Tokenize(html, problems))
            {
                var top = stack[stack.Count - 1];
                switch (t.Kind)
                {
                    case HtmlTokenKind.Text:
                        var text = new HtmlText(t.Text, t.Pos) { Parent = top };
                        top.Children.Add(text);
                        break;
                    case HtmlTokenKind.StartTag:
                        var el = new HtmlElement(t.Name, t.Pos, t.Attributes) { Parent = top };
                        top.Children.Add(el);
                        if (!HtmlTokenizer.IsVoid(t.Name) && !t.SelfClosing)
                        {
                            stack.Add(el);
                        }

                        break;
                    case HtmlTokenKind.EndTag:
                        if (HtmlTokenizer.IsVoid(t.Name))
                        {
                            problems.Add(t.Pos.Problem("</" + t.Name + ">", "<" + t.Name + "> is a void element and has no end tag"));
                            break;
                        }

                        var at = -1;
                        for (var i = stack.Count - 1; i > 0; i--)
                        {
                            if (stack[i].Name == t.Name)
                            {
                                at = i;
                                break;
                            }
                        }

                        if (at < 0)
                        {
                            problems.Add(t.Pos.Problem("</" + t.Name + ">", "end tag </" + t.Name + "> has no open <" + t.Name + ">"));
                            break;
                        }

                        if (at != stack.Count - 1)
                        {
                            problems.Add(t.Pos.Problem("</" + t.Name + ">", "end tag </" + t.Name + "> while <" + stack[stack.Count - 1].Name + "> is still open"));
                        }

                        stack.RemoveRange(at, stack.Count - at);
                        break;
                }
            }

            for (var i = stack.Count - 1; i > 0; i--)
            {
                problems.Add(stack[i].Pos.Problem("<" + stack[i].Name + ">", "element <" + stack[i].Name + "> is not closed"));
            }

            return root;
        }
    }
}
