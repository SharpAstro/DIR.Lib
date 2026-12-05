using System.Collections.Generic;

namespace DIR.Lib.Html
{
    internal sealed class CssCompound
    {
        public string? Tag { get; set; }

        public string? Id { get; set; }

        public List<string> Classes { get; } = new List<string>();

        public bool Hover { get; set; }
    }

    /// <summary>A complex selector: compounds joined by descendant (' ') or child ('&gt;') combinators.</summary>
    internal sealed class CssSelector
    {
        public List<CssCompound> Parts { get; } = new List<CssCompound>();

        /// <summary>Combinators[i] joins Parts[i - 1] to Parts[i]; Combinators[0] is unused.</summary>
        public List<char> Combinators { get; } = new List<char>();

        public string Text { get; set; } = "";

        public bool Hover => Parts[Parts.Count - 1].Hover;

        /// <summary>As CSS counts it: ids, then classes and pseudo-classes, then types, packed so a plain int compares.</summary>
        public int Specificity { get; set; }
    }

    internal static class CssSelectorParser
    {
        private static bool IsSpace(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\f';

        private static bool IsIdent(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_' || c > 0x7F;

        /// <summary>Parses the selector in [start, end) (already trimmed). An unsupported or malformed one is a problem at
        /// the selector's start, and null.</summary>
        public static CssSelector? Parse(SourceText src, int start, int end, List<HtmlProblem> problems)
        {
            var s = src.Text;
            var text = s.Substring(start, end - start);
            var result = new CssSelector { Text = text };

            string? Fail(string why)
            {
                problems.Add(src.At(start).Problem(text, "selector '" + text + "' is not supported (" + why + ")"));
                return null;
            }

            var i = start;
            var expectCompound = true;
            var comb = ' ';
            var ids = 0;
            var classes = 0;
            var types = 0;
            while (i < end)
            {
                var sawSpace = false;
                while (i < end && IsSpace(s[i]))
                {
                    i++;
                    sawSpace = true;
                }

                if (i >= end)
                {
                    break;
                }

                var c = s[i];
                if (c == '>')
                {
                    if (expectCompound)
                    {
                        Fail("a combinator needs a selector before it");
                        return null;
                    }

                    comb = '>';
                    expectCompound = true;
                    i++;
                    continue;
                }

                if (c == '+')
                {
                    Fail("adjacent sibling combinator");
                    return null;
                }

                if (c == '~')
                {
                    Fail("general sibling combinator");
                    return null;
                }

                if (!expectCompound && sawSpace)
                {
                    comb = ' ';
                    expectCompound = true;
                }

                var compound = new CssCompound();
                var any = false;
                while (i < end && !IsSpace(s[i]) && s[i] != '>' && s[i] != '+' && s[i] != '~')
                {
                    c = s[i];
                    if (c == '*')
                    {
                        if (any)
                        {
                            Fail("malformed selector");
                            return null;
                        }

                        i++;
                        any = true;
                        continue;
                    }

                    if (c == '[')
                    {
                        Fail("attribute selector");
                        return null;
                    }

                    if (c == '.' || c == '#')
                    {
                        var j = i + 1;
                        while (j < end && IsIdent(s[j]))
                        {
                            j++;
                        }

                        if (j == i + 1)
                        {
                            Fail("malformed selector");
                            return null;
                        }

                        var name = s.Substring(i + 1, j - i - 1);
                        if (c == '.')
                        {
                            compound.Classes.Add(name);
                            classes++;
                        }
                        else
                        {
                            compound.Id = name;
                            ids++;
                        }

                        i = j;
                    }
                    else if (c == ':')
                    {
                        if (i + 1 < end && s[i + 1] == ':')
                        {
                            Fail("pseudo-element");
                            return null;
                        }

                        var j = i + 1;
                        while (j < end && IsIdent(s[j]))
                        {
                            j++;
                        }

                        var name = s.Substring(i + 1, j - i - 1).ToLowerInvariant();
                        if (name != "hover" || (j < end && s[j] == '('))
                        {
                            Fail("pseudo-class :" + name);
                            return null;
                        }

                        compound.Hover = true;
                        classes++;
                        i = j;
                    }
                    else if (IsIdent(c) && !any)
                    {
                        var j = i;
                        while (j < end && IsIdent(s[j]))
                        {
                            j++;
                        }

                        compound.Tag = s.Substring(i, j - i).ToLowerInvariant();
                        types++;
                        i = j;
                    }
                    else
                    {
                        Fail("malformed selector");
                        return null;
                    }

                    any = true;
                }

                if (!any)
                {
                    Fail("malformed selector");
                    return null;
                }

                result.Parts.Add(compound);
                result.Combinators.Add(comb);
                expectCompound = false;
            }

            if (result.Parts.Count == 0 || expectCompound)
            {
                Fail("a combinator needs a selector after it");
                return null;
            }

            for (var p = 0; p < result.Parts.Count - 1; p++)
            {
                if (result.Parts[p].Hover)
                {
                    Fail(":hover is only supported on the last compound");
                    return null;
                }
            }

            result.Specificity = (ids > 255 ? 255 : ids) * 65536 + (classes > 255 ? 255 : classes) * 256 + (types > 255 ? 255 : types);
            return result;
        }
    }
}
