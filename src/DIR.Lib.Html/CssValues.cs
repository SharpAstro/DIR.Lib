using System;
using System.Collections.Generic;
using System.Globalization;

namespace DIR.Lib.Html
{
    /// <summary>Readers for the CSS values the translator uses: colours and lengths. A value outside the subset is a
    /// problem at the value's position and the reader returns false.</summary>
    internal static class CssValues
    {
        /// <summary>The 17 UiPalette roles a colour may name as var(--Role). Copied from DIR.Lib's prototype-format.md
        /// (Colours), because this project cannot reference DIR.Lib.</summary>
        public static readonly string[] Roles =
        {
            "ContentBg", "PanelBg", "HeaderBg", "Separator", "SeparatorStrong", "BodyText", "DimText", "HeaderText",
            "Accent", "AccentAlt", "Selection", "SelectionText", "Focus", "Info", "Warn", "Error", "Success",
        };

        private static readonly Dictionary<string, string> Named = new Dictionary<string, string>
        {
            ["black"] = "#000000", ["silver"] = "#c0c0c0", ["gray"] = "#808080", ["white"] = "#ffffff",
            ["maroon"] = "#800000", ["red"] = "#ff0000", ["purple"] = "#800080", ["fuchsia"] = "#ff00ff",
            ["green"] = "#008000", ["lime"] = "#00ff00", ["olive"] = "#808000", ["yellow"] = "#ffff00",
            ["navy"] = "#000080", ["blue"] = "#0000ff", ["teal"] = "#008080", ["aqua"] = "#00ffff",
            ["transparent"] = "#00000000",
        };

        /// <summary>Reads a colour to "#rrggbb", "#rrggbbaa", or a palette role name (from var(--Role)).</summary>
        public static bool TryReadColor(string text, Loc pos, ICollection<HtmlProblem> problems, out string value)
        {
            value = "";
            var t = text.Trim();
            if (t.Length > 0 && t[0] == '#')
            {
                var hex = t.Substring(1).ToLowerInvariant();
                if (IsHex(hex) && (hex.Length == 3 || hex.Length == 4))
                {
                    var sb = new System.Text.StringBuilder("#");
                    foreach (var ch in hex)
                    {
                        sb.Append(ch).Append(ch);
                    }

                    value = sb.ToString();
                    return true;
                }

                if (IsHex(hex) && (hex.Length == 6 || hex.Length == 8))
                {
                    value = "#" + hex;
                    return true;
                }

                return Fail(text, pos, problems, "colour '" + t + "' is not #rgb, #rgba, #rrggbb or #rrggbbaa");
            }

            var lower = t.ToLowerInvariant();
            if (Named.TryGetValue(lower, out var named))
            {
                value = named;
                return true;
            }

            if ((lower.StartsWith("rgb(", StringComparison.Ordinal) || lower.StartsWith("rgba(", StringComparison.Ordinal)) && lower.EndsWith(")", StringComparison.Ordinal))
            {
                var open = lower.IndexOf('(');
                var args = lower.Substring(open + 1, lower.Length - open - 2).Split(',');
                if ((args.Length == 3 || args.Length == 4) && TryChannel(args[0], out var r) && TryChannel(args[1], out var g) && TryChannel(args[2], out var b))
                {
                    var hex = "#" + r.ToString("x2", CultureInfo.InvariantCulture) + g.ToString("x2", CultureInfo.InvariantCulture) + b.ToString("x2", CultureInfo.InvariantCulture);
                    if (args.Length == 3)
                    {
                        value = hex;
                        return true;
                    }

                    if (TryAlpha(args[3], out var a))
                    {
                        value = hex + a.ToString("x2", CultureInfo.InvariantCulture);
                        return true;
                    }
                }

                return Fail(text, pos, problems, "colour '" + t + "' is not a valid rgb() or rgba()");
            }

            if (lower.StartsWith("var(", StringComparison.Ordinal) && lower.EndsWith(")", StringComparison.Ordinal))
            {
                var inner = t.Substring(4, t.Length - 5).Trim();
                if (inner.StartsWith("--", StringComparison.Ordinal) && Array.IndexOf(Roles, inner.Substring(2)) >= 0)
                {
                    value = inner.Substring(2);
                    return true;
                }

                return Fail(text, pos, problems, "'" + t + "' is not var(--Role) of a palette role");
            }

            return Fail(text, pos, problems, "colour '" + t + "' is not supported");
        }

        /// <summary>Reads a length in px; a unitless 0 is 0.</summary>
        public static bool TryReadLength(string text, Loc pos, ICollection<HtmlProblem> problems, out double px)
        {
            px = 0;
            var t = text.Trim().ToLowerInvariant();
            var number = t.EndsWith("px", StringComparison.Ordinal) ? t.Substring(0, t.Length - 2) : t;
            var unitless = number.Length == t.Length;
            if (number.Length > 0 && (char.IsDigit(number[number.Length - 1]) || number[number.Length - 1] == '.')
                && double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                && !double.IsNaN(v) && !double.IsInfinity(v) && (!unitless || v == 0))
            {
                px = v;
                return true;
            }

            return Fail(text, pos, problems, "length '" + text.Trim() + "' is not a px length or 0");
        }

        private static bool Fail(string text, Loc pos, ICollection<HtmlProblem> problems, string message)
        {
            problems.Add(pos.Problem(text.Trim(), message));
            return false;
        }

        private static bool IsHex(string s)
        {
            foreach (var c in s)
            {
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
                {
                    return false;
                }
            }

            return s.Length > 0;
        }

        private static bool TryChannel(string s, out int v)
        {
            s = s.Trim();
            v = 0;
            var percent = s.EndsWith("%", StringComparison.Ordinal);
            if (!double.TryParse(percent ? s.Substring(0, s.Length - 1) : s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || double.IsNaN(d) || double.IsInfinity(d))
            {
                return false;
            }

            d = percent ? d * 255.0 / 100.0 : d;
            v = (int)Math.Round(Math.Max(0, Math.Min(255, d)), MidpointRounding.AwayFromZero);
            return true;
        }

        private static bool TryAlpha(string s, out int v)
        {
            s = s.Trim();
            v = 0;
            var percent = s.EndsWith("%", StringComparison.Ordinal);
            if (!double.TryParse(percent ? s.Substring(0, s.Length - 1) : s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || double.IsNaN(d) || double.IsInfinity(d))
            {
                return false;
            }

            d = percent ? d / 100.0 : d;
            v = (int)Math.Round(Math.Max(0, Math.Min(1, d)) * 255.0, MidpointRounding.AwayFromZero);
            return true;
        }
    }
}
