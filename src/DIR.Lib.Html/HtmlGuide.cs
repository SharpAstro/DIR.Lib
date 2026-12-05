using System;
using System.IO;

namespace DIR.Lib.Html
{
    /// <summary>
    /// The guide to the HTML and CSS subset (<c>src/DIR.Lib/Prototype/html-for-ui.md</c>), as it shipped in this
    /// assembly. A host that tells an author what the subset reads (pilot's designer brief) quotes it from here, so the
    /// text always matches the translator it builds with.
    /// </summary>
    public static class HtmlGuide
    {
        private const string ResourceName = "DIR.Lib.Html.html-for-ui.md";

        private static readonly Lazy<string> TextLazy = new Lazy<string>(Load);

        /// <summary>The whole guide, markdown, with LF line ends.</summary>
        public static string Text => TextLazy.Value;

        /// <summary>The guide's "Where it differs from a browser" list: where the translator lays out or reads a
        /// document differently from a browser.</summary>
        public static string BrowserDifferences => Section("Where it differs from a browser")
            ?? throw new InvalidOperationException("html-for-ui.md has no 'Where it differs from a browser' section");

        /// <summary>The body of the guide's <c>## heading</c> section, up to the next <c>## </c> heading, without blank
        /// lines at either end; null when the guide has no such section.</summary>
        public static string? Section(string heading)
        {
            var lines = Text.Split('\n');
            var start = Array.IndexOf(lines, "## " + heading);
            if (start < 0)
            {
                return null;
            }

            var end = start + 1;
            while (end < lines.Length && !lines[end].StartsWith("## ", StringComparison.Ordinal))
            {
                end++;
            }

            return string.Join("\n", lines, start + 1, end - start - 1).Trim('\n');
        }

        private static string Load()
        {
            using (var stream = typeof(HtmlGuide).Assembly.GetManifestResourceStream(ResourceName)
                ?? throw new InvalidOperationException("the guide resource " + ResourceName + " is missing from DIR.Lib.Html"))
            using (var reader = new StreamReader(stream))
            {
                return reader.ReadToEnd().Replace("\r\n", "\n");
            }
        }
    }
}
