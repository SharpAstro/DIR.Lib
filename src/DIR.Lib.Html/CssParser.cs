using System;
using System.Collections.Generic;
using System.Text;

namespace DIR.Lib.Html
{
    internal sealed class CssDeclaration
    {
        public CssDeclaration(string name, string value, Loc pos, Loc valuePos)
        {
            Name = name;
            Value = value;
            Pos = pos;
            ValuePos = valuePos;
        }

        /// <summary>Lower-case property name.</summary>
        public string Name { get; }

        public string Value { get; }

        /// <summary>Where the property name starts.</summary>
        public Loc Pos { get; }

        public Loc ValuePos { get; }
    }

    internal sealed class CssRule
    {
        public List<CssSelector> Selectors { get; } = new List<CssSelector>();

        public List<CssDeclaration> Declarations { get; } = new List<CssDeclaration>();

        public Loc Pos { get; set; }

        /// <summary>Source order across every sheet of a document, set by the cascade.</summary>
        public int Order { get; set; }
    }

    /// <summary>Parser for the CSS subset: rule sets, comma selector lists, declarations, comments. At-rules and !important
    /// are problems, as is any property name outside <see cref="CssProperties"/>.</summary>
    internal static class CssParser
    {
        private static bool IsSpace(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\f';

        /// <summary>Parses a stylesheet whose first character is at <paramref name="start"/> (the file, line and column in
        /// the source it came from).</summary>
        public static List<CssRule> ParseStylesheet(string text, Loc start, List<HtmlProblem> problems)
        {
            var src = new SourceText(text, start);
            var rules = new List<CssRule>();
            var i = 0;
            var n = text.Length;
            while (true)
            {
                i = SkipSpaceAndComments(src, i, n, problems);
                if (i >= n)
                {
                    break;
                }

                if (text[i] == '@')
                {
                    var j = i + 1;
                    while (j < n && (char.IsLetterOrDigit(text[j]) || text[j] == '-'))
                    {
                        j++;
                    }

                    var name = text.Substring(i, j - i);
                    problems.Add(src.At(i).Problem(name, "at-rule " + name + " is not supported"));
                    i = SkipAtRule(text, j);
                    continue;
                }

                if (text[i] == '}')
                {
                    problems.Add(src.At(i).Problem("}", "unexpected '}'"));
                    i++;
                    continue;
                }

                var open = FindTopLevel(text, i, n, '{');
                if (open < 0)
                {
                    problems.Add(src.At(i).Problem(Trim(text, i, n), "rule has no '{' block"));
                    break;
                }

                var close = FindTopLevel(text, open + 1, n, '}');
                var blockEnd = close < 0 ? n : close;
                if (close < 0)
                {
                    problems.Add(src.At(i).Problem(Trim(text, i, open), "rule is not closed"));
                }

                var rule = new CssRule { Pos = src.At(i) };
                var allSelectorsOk = true;
                var partStart = i;
                while (partStart <= open)
                {
                    var comma = FindTopLevel(text, partStart, open, ',');
                    var partEnd = comma < 0 ? open : comma;
                    var a = partStart;
                    var b = partEnd;
                    while (a < b && IsSpace(text[a]))
                    {
                        a++;
                    }

                    while (b > a && IsSpace(text[b - 1]))
                    {
                        b--;
                    }

                    if (a == b)
                    {
                        problems.Add(src.At(partStart).Problem("", "empty selector"));
                        allSelectorsOk = false;
                    }
                    else
                    {
                        var sel = CssSelectorParser.Parse(src, a, b, problems);
                        if (sel == null)
                        {
                            allSelectorsOk = false;
                        }
                        else
                        {
                            rule.Selectors.Add(sel);
                        }
                    }

                    if (comma < 0)
                    {
                        break;
                    }

                    partStart = comma + 1;
                }

                // Declarations are checked even when the rule is left out: an unknown property is a problem
                // whether or not its rule matches anything.
                var decls = ParseDeclarations(src, open + 1, blockEnd, problems);
                if (allSelectorsOk)
                {
                    rule.Declarations.AddRange(decls);
                    rules.Add(rule);
                }

                i = close < 0 ? n : close + 1;
            }

            return rules;
        }

        /// <summary>Parses the declarations of a style attribute; <paramref name="start"/> is where its value starts in the HTML.</summary>
        public static List<CssDeclaration> ParseDeclarations(string text, Loc start, List<HtmlProblem> problems)
        {
            return ParseDeclarations(new SourceText(text, start), 0, text.Length, problems);
        }

        private static List<CssDeclaration> ParseDeclarations(SourceText src, int start, int end, List<HtmlProblem> problems)
        {
            var text = src.Text;
            var result = new List<CssDeclaration>();
            var i = start;
            while (i < end)
            {
                var semi = FindTopLevel(text, i, end, ';');
                var segEnd = semi < 0 ? end : semi;
                ParseDeclaration(src, i, segEnd, result, problems);
                i = segEnd + 1;
            }

            return result;
        }

        private static void ParseDeclaration(SourceText src, int a, int b, List<CssDeclaration> result, List<HtmlProblem> problems)
        {
            var text = src.Text;
            a = SkipSpaceAndComments(src, a, b, null);
            if (a >= b)
            {
                return;
            }

            var colon = FindTopLevel(text, a, b, ':');
            if (colon < 0)
            {
                problems.Add(src.At(a).Problem(Trim(text, a, b), "declaration '" + Trim(text, a, b) + "' has no ':'"));
                return;
            }

            var nameEnd = colon;
            while (nameEnd > a && IsSpace(text[nameEnd - 1]))
            {
                nameEnd--;
            }

            var name = text.Substring(a, nameEnd - a).ToLowerInvariant();
            var vs = colon + 1;
            while (vs < b && IsSpace(text[vs]))
            {
                vs++;
            }

            var ok = true;
            if (!CssProperties.IsKnown(name))
            {
                problems.Add(src.At(a).Problem(name, "property '" + name + "' is not in the supported subset"));
                ok = false;
            }

            var bang = FindTopLevel(text, vs, b, '!');
            var valueEnd = bang < 0 ? b : bang;
            if (bang >= 0)
            {
                var rest = Trim(text, bang + 1, b);
                var subject = rest.Equals("important", StringComparison.OrdinalIgnoreCase) ? "!important" : "!" + rest;
                problems.Add(src.At(bang).Problem(subject, subject == "!important" ? "!important is not supported" : "unexpected '!" + rest + "'"));
                ok = false;
            }

            var value = StripComments(Trim(text, vs, valueEnd));
            if (value.Length == 0 && bang < 0)
            {
                problems.Add(src.At(a).Problem(name, "declaration of '" + name + "' has no value"));
                ok = false;
            }

            if (ok)
            {
                result.Add(new CssDeclaration(name, value, src.At(a), src.At(vs)));
            }
        }

        private static string Trim(string text, int a, int b)
        {
            while (a < b && IsSpace(text[a]))
            {
                a++;
            }

            while (b > a && IsSpace(text[b - 1]))
            {
                b--;
            }

            return text.Substring(a, b - a);
        }

        private static string StripComments(string s)
        {
            if (s.IndexOf("/*", StringComparison.Ordinal) < 0)
            {
                return s;
            }

            var sb = new StringBuilder();
            var i = 0;
            while (i < s.Length)
            {
                if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '*')
                {
                    var close = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = close < 0 ? s.Length : close + 2;
                }
                else
                {
                    sb.Append(s[i++]);
                }
            }

            return sb.ToString().Trim();
        }

        /// <summary>Skips whitespace and comments; an unclosed comment is a problem when a list is given.</summary>
        private static int SkipSpaceAndComments(SourceText src, int i, int n, List<HtmlProblem>? problems)
        {
            var text = src.Text;
            while (i < n)
            {
                if (IsSpace(text[i]))
                {
                    i++;
                }
                else if (text[i] == '/' && i + 1 < n && text[i + 1] == '*')
                {
                    var close = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (close < 0 || close + 2 > n)
                    {
                        problems?.Add(src.At(i).Problem("/*", "comment is not closed"));
                        return n;
                    }

                    i = close + 2;
                }
                else
                {
                    break;
                }
            }

            return i;
        }

        /// <summary>The first <paramref name="target"/> in [i, n) outside strings, comments and parentheses, or -1.</summary>
        private static int FindTopLevel(string text, int i, int n, char target)
        {
            var depth = 0;
            while (i < n)
            {
                var c = text[i];
                if (c == '/' && i + 1 < n && text[i + 1] == '*')
                {
                    var close = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (close < 0)
                    {
                        return -1;
                    }

                    i = close + 2;
                    continue;
                }

                if (c == '"' || c == '\'')
                {
                    i++;
                    while (i < n && text[i] != c)
                    {
                        if (text[i] == '\\')
                        {
                            i++;
                        }

                        i++;
                    }

                    i++;
                    continue;
                }

                if (c == target && depth == 0)
                {
                    return i;
                }

                if (c == '(')
                {
                    depth++;
                }
                else if (c == ')' && depth > 0)
                {
                    depth--;
                }

                i++;
            }

            return -1;
        }

        /// <summary>Skips an at-rule from after its name: to its ';', or past its balanced { } block.</summary>
        private static int SkipAtRule(string text, int i)
        {
            var n = text.Length;
            var brace = FindTopLevel(text, i, n, '{');
            var semi = FindTopLevel(text, i, n, ';');
            if (brace < 0 || (semi >= 0 && semi < brace))
            {
                return semi < 0 ? n : semi + 1;
            }

            var depth = 0;
            for (var k = brace; k < n; k++)
            {
                if (text[k] == '{')
                {
                    depth++;
                }
                else if (text[k] == '}' && --depth == 0)
                {
                    return k + 1;
                }
            }

            return n;
        }
    }
}
