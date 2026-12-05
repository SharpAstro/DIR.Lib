using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DIR.Lib.Html
{
    internal enum HtmlTokenKind { Doctype, StartTag, EndTag, Text, Comment }

    internal sealed class HtmlAttribute
    {
        public HtmlAttribute(string name, string value, bool hasValue, Loc pos, Loc valuePos)
        {
            Name = name;
            Value = value;
            HasValue = hasValue;
            Pos = pos;
            ValuePos = valuePos;
        }

        public string Name { get; }

        /// <summary>The decoded value; empty for a bare attribute.</summary>
        public string Value { get; }

        public bool HasValue { get; }

        /// <summary>Where the name starts.</summary>
        public Loc Pos { get; }

        /// <summary>Where the value starts (inside the quotes), the base for a style attribute's declarations.</summary>
        public Loc ValuePos { get; }
    }

    internal sealed class HtmlToken
    {
        public HtmlToken(HtmlTokenKind kind, string name, string text, Loc pos)
        {
            Kind = kind;
            Name = name;
            Text = text;
            Pos = pos;
        }

        public HtmlTokenKind Kind { get; }

        /// <summary>Lower-case tag name.</summary>
        public string Name { get; }

        /// <summary>Decoded text of a text token (raw inside style); the body of a comment.</summary>
        public string Text { get; }

        /// <summary>The '&lt;' of a tag, the first character of a text run.</summary>
        public Loc Pos { get; }

        public List<HtmlAttribute> Attributes { get; } = new List<HtmlAttribute>();

        public bool SelfClosing { get; set; }
    }

    /// <summary>Tokenizer for well-formed HTML: doctype, tags with quoted, unquoted or bare attributes, text, comments,
    /// raw text inside style, and the entities &amp;amp; &amp;lt; &amp;gt; &amp;quot; &amp;#N; &amp;#xN;.</summary>
    internal sealed class HtmlTokenizer
    {
        private readonly SourceText _src;
        private readonly string _s;
        private readonly List<HtmlProblem> _problems;
        private readonly List<HtmlToken> _tokens = new List<HtmlToken>();

        private HtmlTokenizer(string html, List<HtmlProblem> problems)
        {
            _src = new SourceText(html, new Loc(null, 1, 1));
            _s = html;
            _problems = problems;
        }

        public static List<HtmlToken> Tokenize(string html, List<HtmlProblem> problems)
        {
            var t = new HtmlTokenizer(html, problems);
            t.Run();
            return t._tokens;
        }

        public static bool IsVoid(string name)
        {
            switch (name)
            {
                case "area": case "base": case "br": case "col": case "embed": case "hr": case "img":
                case "input": case "link": case "meta": case "source": case "track": case "wbr":
                    return true;
                default:
                    return false;
            }
        }

        private void Problem(int offset, string subject, string message) => _problems.Add(_src.At(offset).Problem(subject, message));

        private bool StartsWith(int i, string what) => string.CompareOrdinal(_s, i, what, 0, what.Length) == 0;

        private bool StartsWithIgnoreCase(int i, string what) => string.Compare(_s, i, what, 0, what.Length, StringComparison.OrdinalIgnoreCase) == 0;

        private static bool IsSpace(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\f';

        private static bool IsLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');

        private void Run()
        {
            var i = 0;
            var n = _s.Length;
            while (i < n)
            {
                if (_s[i] != '<')
                {
                    var end = _s.IndexOf('<', i);
                    if (end < 0)
                    {
                        end = n;
                    }

                    _tokens.Add(new HtmlToken(HtmlTokenKind.Text, "", Decode(i, end), _src.At(i)));
                    i = end;
                    continue;
                }

                if (StartsWith(i, "<!--"))
                {
                    var close = _s.IndexOf("-->", i + 4, StringComparison.Ordinal);
                    if (close < 0)
                    {
                        Problem(i, "<!--", "comment is not closed");
                        return;
                    }

                    _tokens.Add(new HtmlToken(HtmlTokenKind.Comment, "", _s.Substring(i + 4, close - i - 4), _src.At(i)));
                    i = close + 3;
                }
                else if (StartsWith(i, "<!"))
                {
                    var close = _s.IndexOf('>', i);
                    if (!StartsWithIgnoreCase(i, "<!doctype"))
                    {
                        Problem(i, "<!", "markup declaration is not supported");
                    }
                    else
                    {
                        _tokens.Add(new HtmlToken(HtmlTokenKind.Doctype, "", "", _src.At(i)));
                    }

                    if (close < 0)
                    {
                        Problem(i, "<!", "declaration is not closed");
                        return;
                    }

                    i = close + 1;
                }
                else if (i + 2 < n && _s[i + 1] == '/' && IsLetter(_s[i + 2]))
                {
                    i = EndTag(i);
                }
                else if (i + 1 < n && IsLetter(_s[i + 1]))
                {
                    i = StartTag(i);
                }
                else
                {
                    Problem(i, "<", "stray '<' (write &lt; for a literal one)");
                    i++;
                }
            }
        }

        private static bool IsNameChar(char c) => IsLetter(c) || (c >= '0' && c <= '9') || c == '-' || c == ':' || c == '_';

        private int EndTag(int i)
        {
            var j = i + 2;
            while (j < _s.Length && IsNameChar(_s[j]))
            {
                j++;
            }

            var name = _s.Substring(i + 2, j - i - 2).ToLowerInvariant();
            while (j < _s.Length && IsSpace(_s[j]))
            {
                j++;
            }

            if (j >= _s.Length || _s[j] != '>')
            {
                Problem(i, "</" + name, "end tag </" + name + "> is not closed");
                var close = _s.IndexOf('>', j);
                j = close < 0 ? _s.Length : close;
            }

            _tokens.Add(new HtmlToken(HtmlTokenKind.EndTag, name, "", _src.At(i)));
            return Math.Min(j + 1, _s.Length);
        }

        private int StartTag(int i)
        {
            var n = _s.Length;
            var j = i + 1;
            while (j < n && IsNameChar(_s[j]))
            {
                j++;
            }

            var name = _s.Substring(i + 1, j - i - 1).ToLowerInvariant();
            var token = new HtmlToken(HtmlTokenKind.StartTag, name, "", _src.At(i));
            var closed = false;
            while (j < n)
            {
                while (j < n && IsSpace(_s[j]))
                {
                    j++;
                }

                if (j >= n)
                {
                    break;
                }

                var c = _s[j];
                if (c == '>')
                {
                    j++;
                    closed = true;
                    break;
                }

                if (c == '/')
                {
                    if (j + 1 < n && _s[j + 1] == '>')
                    {
                        token.SelfClosing = true;
                        j += 2;
                        closed = true;
                        break;
                    }

                    j++;
                    continue;
                }

                var nameStart = j;
                while (j < n && !IsSpace(_s[j]) && _s[j] != '=' && _s[j] != '>' && _s[j] != '/' && _s[j] != '"' && _s[j] != '\'' && _s[j] != '<')
                {
                    j++;
                }

                if (j == nameStart)
                {
                    Problem(j, _s[j].ToString(), "unexpected '" + _s[j] + "' in tag <" + name + ">");
                    j++;
                    continue;
                }

                var attrName = _s.Substring(nameStart, j - nameStart).ToLowerInvariant();
                var attrPos = _src.At(nameStart);
                var k = j;
                while (k < n && IsSpace(_s[k]))
                {
                    k++;
                }

                if (k >= n || _s[k] != '=')
                {
                    token.Attributes.Add(new HtmlAttribute(attrName, "", false, attrPos, attrPos));
                    continue;
                }

                k++;
                while (k < n && IsSpace(_s[k]))
                {
                    k++;
                }

                if (k < n && (_s[k] == '"' || _s[k] == '\''))
                {
                    var quote = _s[k];
                    var close = _s.IndexOf(quote, k + 1);
                    if (close < 0)
                    {
                        Problem(k, attrName, "value of attribute '" + attrName + "' is not closed");
                        j = n;
                        break;
                    }

                    token.Attributes.Add(new HtmlAttribute(attrName, Decode(k + 1, close), true, attrPos, _src.At(k + 1)));
                    j = close + 1;
                }
                else
                {
                    var vs = k;
                    while (k < n && !IsSpace(_s[k]) && _s[k] != '>')
                    {
                        k++;
                    }

                    token.Attributes.Add(new HtmlAttribute(attrName, Decode(vs, k), true, attrPos, _src.At(vs)));
                    j = k;
                }
            }

            if (!closed)
            {
                Problem(i, "<" + name, "tag <" + name + "> is not closed");
            }

            _tokens.Add(token);
            if (name == "style" && closed && !token.SelfClosing)
            {
                var close = IndexOfIgnoreCase("</style", j);
                var end = close < 0 ? n : close;
                if (end > j)
                {
                    _tokens.Add(new HtmlToken(HtmlTokenKind.Text, "", _s.Substring(j, end - j), _src.At(j)));
                }

                j = end;
            }

            return j;
        }

        private int IndexOfIgnoreCase(string what, int from)
        {
            return _s.IndexOf(what, from, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Decodes the entities in [start, end); anything but the supported ones is a problem at its '&amp;'.</summary>
        private string Decode(int start, int end)
        {
            if (_s.IndexOf('&', start, end - start) < 0)
            {
                return _s.Substring(start, end - start);
            }

            var sb = new StringBuilder();
            var i = start;
            while (i < end)
            {
                var c = _s[i];
                if (c != '&')
                {
                    sb.Append(c);
                    i++;
                    continue;
                }

                var semi = -1;
                for (var k = i + 1; k < end && k <= i + 12; k++)
                {
                    if (_s[k] == ';')
                    {
                        semi = k;
                        break;
                    }
                }

                var body = semi < 0 ? "" : _s.Substring(i + 1, semi - i - 1);
                if (semi >= 0 && TryEntity(body, out var text))
                {
                    sb.Append(text);
                    i = semi + 1;
                    continue;
                }

                var shown = semi < 0 ? "&" : "&" + body + ";";
                Problem(i, shown, semi < 0 ? "'&' starts no known entity (write &amp;amp;)" : "unknown entity " + shown);
                sb.Append(c);
                i++;
            }

            return sb.ToString();
        }

        private static bool TryEntity(string body, out string text)
        {
            text = "";
            switch (body)
            {
                case "amp": text = "&"; return true;
                case "lt": text = "<"; return true;
                case "gt": text = ">"; return true;
                case "quot": text = "\""; return true;
            }

            if (body.Length < 2 || body[0] != '#')
            {
                return false;
            }

            var hex = body[1] == 'x' || body[1] == 'X';
            var digits = hex ? body.Substring(2) : body.Substring(1);
            if (digits.Length == 0 || digits.Length > 8)
            {
                return false;
            }

            if (!int.TryParse(digits, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out var cp))
            {
                return false;
            }

            if (cp <= 0 || cp > 0x10FFFF || (cp >= 0xD800 && cp <= 0xDFFF))
            {
                return false;
            }

            text = char.ConvertFromUtf32(cp);
            return true;
        }
    }
}
