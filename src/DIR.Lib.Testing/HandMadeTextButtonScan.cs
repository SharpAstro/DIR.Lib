using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace DIR.Lib.Testing;

/// <summary>
/// The scan behind a consumer's "every text button is a Builder.Button" guard: a text button is
/// <c>Layout.Builder.Button</c>, never a <c>Builder.Text</c> leaf made clickable with a <c>HitResult.ButtonHit</c>. A
/// hand-made one has its own height, font and padding, so two buttons side by side differ and a row that holds one is
/// cropped; the engine's button is one look.
/// <para>
/// The scan reads source text only (no Roslyn, no reference to DIR.Lib). For each hit-making call (by default
/// <c>.Clickable(</c>, <c>.Follows(</c> and <c>.Pressable(</c>) whose first argument is written out as
/// <c>new HitResult.ButtonHit(...)</c> it walks the fluent chain back to its root call and reports the site when the
/// root is <c>Builder.Text</c>. That holds inside a local helper (<c>Btn</c>, <c>ActionBtn</c>) and for a chain that
/// starts at a local variable (<c>var node = Layout.Builder.Text(...)...;</c>, a later <c>node = ...</c>, or a pill built
/// in an if and an else and made clickable from itself): the local's last assignment before the call decides.
/// </para>
/// <para>
/// A site is keyed by file name and the ButtonHit argument as written, with a count where one key repeats in a file.
/// A <c>Clickable</c> whose hit is not written out as a <c>new HitResult.ButtonHit(...)</c> (a hit passed in as a
/// variable, a <c>SlotHit</c>) is not seen, and neither is a chain whose root the text cannot name.
/// </para>
/// <para>
/// A consumer keeps its own list of what is not a text button (a list row, a cycle cell, a glyph mark), each entry with
/// the reason, and its source roots. <see cref="Unlisted"/> and <see cref="Stale"/> compare the counts with that list
/// and return lines; the consumer's test asserts they are empty, so this package needs no test framework.
/// </para>
/// </summary>
public static class HandMadeTextButtonScan
{
    /// <summary>One hand-made site: where, and the ButtonHit argument as written.</summary>
    public readonly record struct Site(int Line, string HitArgument);

    /// <summary>The calls that make a node a hit: <c>.Clickable(</c>, <c>.Follows(</c> and <c>.Pressable(</c>.</summary>
    public static IReadOnlyList<string> DefaultMarkers { get; } = [".Clickable(", ".Follows(", ".Pressable("];

    /// <summary>
    /// Every <see cref="DefaultMarkers"/> call of <paramref name="source"/> with a <c>new HitResult.ButtonHit(...)</c>
    /// whose fluent chain starts at <c>Builder.Text</c>.
    /// </summary>
    public static List<Site> FindHandMadeTextButtons(string source) => FindHandMadeTextButtons(source, DefaultMarkers);

    /// <summary>
    /// Every call named in <paramref name="markers"/> (each written with its leading dot and trailing parenthesis, as
    /// <c>.Clickable(</c>) of <paramref name="source"/> with a <c>new HitResult.ButtonHit(...)</c> whose fluent chain
    /// starts at <c>Builder.Text</c>. A call not named is not seen. Sites come back in marker order, then source order.
    /// </summary>
    public static List<Site> FindHandMadeTextButtons(string source, IEnumerable<string> markers)
    {
        var sites = new List<Site>();
        foreach (var marker in markers)
        {
            CheckMarker(marker);
            var from = 0;
            while (source.IndexOf(marker, from, StringComparison.Ordinal) is var at and >= 0)
            {
                from = at + marker.Length;
                var open = at + marker.Length - 1;
                var close = MatchForward(source, open);
                if (close < 0)
                {
                    continue;
                }

                var argStart = open + 1;
                while (argStart < close && char.IsWhiteSpace(source[argStart]))
                {
                    argStart++;
                }

                const string hit = "new HitResult.ButtonHit(";
                if (string.CompareOrdinal(source, argStart, hit, 0, hit.Length) != 0)
                {
                    continue;
                }

                var hitOpen = argStart + hit.Length - 1;
                var hitClose = MatchForward(source, hitOpen);
                if (hitClose < 0)
                {
                    continue;
                }

                if (ChainRoot(source, at) is var root && (root == "Text" || (root.StartsWith('@') && LocalIsText(source, root))))
                {
                    var arg = Normalise(source.Substring(hitOpen + 1, hitClose - hitOpen - 1));
                    sites.Add(new Site(1 + source.Take(at).Count(c => c == '\n'), arg));
                }
            }
        }

        return sites;
    }

    /// <summary>
    /// A marker is a call written with its leading dot and trailing parenthesis (<c>.Clickable(</c>): the scan reads the
    /// argument list from that parenthesis, so one without it would match inside a longer name (<c>.ClickableRow(</c>) or
    /// read the wrong span, and the site would be missed with no sign. Refuse it by name.
    /// </summary>
    private static void CheckMarker(string marker)
    {
        if (marker is null || marker.Length < 3 || marker[0] != '.' || marker[^1] != '(')
        {
            throw new ArgumentException($"A marker is a call written with its leading dot and trailing parenthesis, as \".Clickable(\"; got \"{marker}\".", nameof(marker));
        }
    }

    /// <summary>
    /// The C# files of each of <paramref name="projects"/> (folder names under <paramref name="sourceRoot"/>), the
    /// <c>bin</c> and <c>obj</c> folders left out. A project folder that is missing throws an
    /// <see cref="DirectoryNotFoundException"/> naming the project, so a renamed project cannot make the scan pass by
    /// reading nothing.
    /// </summary>
    public static IEnumerable<string> SourceFiles(string sourceRoot, IEnumerable<string> projects)
    {
        var sep = Path.DirectorySeparatorChar;
        foreach (var project in projects)
        {
            var dir = Path.Combine(sourceRoot, project);
            if (!Directory.Exists(dir))
            {
                throw new DirectoryNotFoundException($"{project} is not under {sourceRoot}");
            }

            foreach (var file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                if (!file.Contains($"{sep}obj{sep}", StringComparison.Ordinal) && !file.Contains($"{sep}bin{sep}", StringComparison.Ordinal))
                {
                    yield return file;
                }
            }
        }
    }

    /// <summary>
    /// The sites of every file in <paramref name="files"/>, counted by key: the file name, a '|', and the ButtonHit
    /// argument as written.
    /// </summary>
    public static Dictionary<string, int> CountSites(IEnumerable<string> files) => CountSites(files, DefaultMarkers);

    /// <summary>
    /// As <see cref="CountSites(IEnumerable{string})"/>, for the calls named in <paramref name="markers"/> only (each
    /// written as <c>.Clickable(</c>), so a consumer can keep the marker set its list was written against.
    /// </summary>
    public static Dictionary<string, int> CountSites(IEnumerable<string> files, IEnumerable<string> markers)
    {
        // Enumerated once: the markers are read for every file.
        var markerList = markers.ToList();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            foreach (var site in FindHandMadeTextButtons(File.ReadAllText(file), markerList))
            {
                var key = $"{Path.GetFileName(file)}|{site.HitArgument}";
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
        }

        return counts;
    }

    /// <summary>
    /// Counts (file, hit) pairs by the same key as <see cref="CountSites(IEnumerable{string})"/>: a consumer tallies its list of entries
    /// with it. A repeated pair counts once per line.
    /// </summary>
    public static Dictionary<string, int> Tally(IEnumerable<(string File, string Hit)> entries)
    {
        var tally = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (file, hit) in entries)
        {
            var key = $"{file}|{hit}";
            tally[key] = tally.GetValueOrDefault(key) + 1;
        }

        return tally;
    }

    /// <summary>
    /// The lines for each key of <paramref name="counts"/> found more often than <paramref name="allowed"/> lists it, in
    /// key order, each written as <c>("File", "hit") = count (listed n)</c>, the (file, hit) form a consumer pastes into
    /// its list. Empty when every site is listed. It asserts nothing.
    /// </summary>
    public static IReadOnlyList<string> Unlisted(IReadOnlyDictionary<string, int> counts, IReadOnlyDictionary<string, int> allowed)
    {
        var lines = new List<string>();
        foreach (var (key, count) in counts.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            var listed = allowed.GetValueOrDefault(key);
            if (count > listed)
            {
                lines.Add($"{Pair(key)} = {count} (listed {listed})");
            }
        }

        return lines;
    }

    /// <summary>
    /// The lines for each key of <paramref name="allowed"/> found less often than it lists, in key order, each written
    /// as <c>("File", "hit") lists n, the scan finds m</c>: the work the entry stood for is done, so the entry is
    /// lowered or deleted and the list only shrinks. Empty when no entry is stale. It asserts nothing.
    /// </summary>
    public static IReadOnlyList<string> Stale(IReadOnlyDictionary<string, int> counts, IReadOnlyDictionary<string, int> allowed)
    {
        var lines = new List<string>();
        foreach (var (key, listed) in allowed.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            var found = counts.GetValueOrDefault(key);
            if (found < listed)
            {
                lines.Add($"{Pair(key)} lists {listed}, the scan finds {found}");
            }
        }

        return lines;
    }

    /// <summary>A key as the (file, hit) pair a list is written in, the hit escaped as a C# string literal body.</summary>
    private static string Pair(string key)
    {
        // A file name holds no '|', so the first one splits the key; the hit may hold one.
        var bar = key.IndexOf('|');
        var file = bar < 0 ? key : key[..bar];
        var hit = bar < 0 ? "" : key[(bar + 1)..];
        return $"(\"{file}\", \"{hit.Replace("\\", "\\\\").Replace("\"", "\\\"")}\")";
    }

    /// <summary>
    /// Whether the local named in <paramref name="root"/> ("@name@position") was last assigned, before that position, from a
    /// fluent chain that starts at <c>Builder.Text</c> (<c>var node = Layout.Builder.Text(...)...;</c>, or a later <c>node = ...</c>).
    /// </summary>
    private static bool LocalIsText(string source, string root)
    {
        var parts = root.Split('@');
        var name = parts[1];
        var position = int.Parse(parts[2], CultureInfo.InvariantCulture);
        var assignment = new Regex(@"(?<![\w.])" + Regex.Escape(name) + @"\s*=(?![=>])");
        // The assignments before the position, latest first. One that builds on the local itself (pill = pill.Bg(...)) changes nothing about what it is: the one before it decides.
        var before = assignment.Matches(source).Where(m => m.Index < position).OrderByDescending(m => m.Index).ToList();
        foreach (var last in before)
        {
            // The initializer's root call: the last name of the dotted path before its first '('.
            var from = last.Index + last.Length;
            var open = source.IndexOf('(', from);
            if (open < 0)
            {
                return false;
            }

            var path = source.Substring(from, open - from).Trim();
            if (path.Contains(';') || path.Contains('=') || path.Contains('?'))
            {
                return false;
            }

            if (path.Split('.')[0].Trim() == name)
            {
                continue;
            }

            return path.Split('.').Last().Trim() == "Text";
        }

        return false;
    }

    private static string Normalise(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Index of the ')' matching the '(' at <paramref name="open"/>, strings skipped; -1 if none.</summary>
    private static int MatchForward(string s, int open)
    {
        var depth = 0;
        for (var i = open; i < s.Length; i++)
        {
            switch (s[i])
            {
                case '"':
                    i = SkipStringForward(s, i);
                    if (i < 0)
                    {
                        return -1;
                    }

                    break;
                case '(':
                    depth++;
                    break;
                case ')':
                    if (--depth == 0)
                    {
                        return i;
                    }

                    break;
            }
        }

        return -1;
    }

    private static int SkipStringForward(string s, int quote)
    {
        for (var i = quote + 1; i < s.Length; i++)
        {
            if (s[i] == '\\')
            {
                i++;
            }
            else if (s[i] == '"')
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// The name of the call that starts the fluent chain whose last link is the '.' at <paramref name="dot"/>, or ""
    /// when the chain starts at something that is not a call. A chain that starts at a local (<c>node.Follows(...)</c>,
    /// <c>pill = pill.BgHover(...).Follows(...)</c>) gives "@name@where it starts", which <see cref="LocalIsText"/> resolves.
    /// </summary>
    private static string ChainRoot(string s, int dot)
    {
        var i = dot - 1;
        while (true)
        {
            i = SkipWhitespaceBack(s, i);
            if (i >= 0 && (char.IsLetterOrDigit(s[i]) || s[i] == '_'))
            {
                // The chain starts at a local (node.Follows(...), pill = pill.BgHover(...).Follows(...)): "@name@where it starts", resolved by LocalIsText.
                var identifierStart = i;
                while (identifierStart > 0 && (char.IsLetterOrDigit(s[identifierStart - 1]) || s[identifierStart - 1] == '_'))
                {
                    identifierStart--;
                }

                var beforeIdentifier = SkipWhitespaceBack(s, identifierStart - 1);
                return beforeIdentifier >= 0 && s[beforeIdentifier] == '.' ? "" : $"@{s.Substring(identifierStart, i - identifierStart + 1)}@{identifierStart}";
            }

            if (i < 0 || s[i] != ')')
            {
                return "";
            }

            var open = MatchBackward(s, i);
            if (open < 0)
            {
                return "";
            }

            var end = SkipWhitespaceBack(s, open - 1);
            if (end >= 0 && s[end] == '>')
            {
                // a generic call: Name<T>(...)
                var lt = s.LastIndexOf('<', end);
                if (lt < 0)
                {
                    return "";
                }

                end = lt - 1;
            }

            var start = end;
            while (start >= 0 && (char.IsLetterOrDigit(s[start]) || s[start] == '_'))
            {
                start--;
            }

            if (start == end)
            {
                return "";
            }

            var name = s.Substring(start + 1, end - start);
            var before = SkipWhitespaceBack(s, start);
            if (before >= 0 && s[before] == '.')
            {
                var receiver = SkipWhitespaceBack(s, before - 1);
                if (receiver >= 0 && s[receiver] == ')')
                {
                    i = receiver;
                    continue;
                }

                if (receiver >= 0 && (char.IsLetterOrDigit(s[receiver]) || s[receiver] == '_'))
                {
                    // A call on a local (pill.BgHover(...)): the chain starts at the local, unless the receiver is a type or namespace (Builder.Text).
                    var receiverStart = receiver;
                    while (receiverStart > 0 && (char.IsLetterOrDigit(s[receiverStart - 1]) || s[receiverStart - 1] == '_'))
                    {
                        receiverStart--;
                    }

                    var beforeReceiver = SkipWhitespaceBack(s, receiverStart - 1);
                    if (char.IsLower(s[receiverStart]) && !(beforeReceiver >= 0 && s[beforeReceiver] == '.'))
                    {
                        // A Text leaf made through a builder held in a lowercase name (b.Text(...), builder.Text(...)) is the root itself, not a local to resolve.
                        if (name == "Text")
                        {
                            return name;
                        }

                        return $"@{s.Substring(receiverStart, receiver - receiverStart + 1)}@{receiverStart}";
                    }
                }
            }

            return name;
        }
    }

    private static int SkipWhitespaceBack(string s, int i)
    {
        while (i >= 0 && char.IsWhiteSpace(s[i]))
        {
            i--;
        }

        return i;
    }

    private static int MatchBackward(string s, int close)
    {
        var depth = 0;
        for (var i = close; i >= 0; i--)
        {
            switch (s[i])
            {
                case '"':
                    i = SkipStringBackward(s, i);
                    if (i < 0)
                    {
                        return -1;
                    }

                    break;
                case ')':
                    depth++;
                    break;
                case '(':
                    if (--depth == 0)
                    {
                        return i;
                    }

                    break;
            }
        }

        return -1;
    }

    private static int SkipStringBackward(string s, int quote)
    {
        for (var i = quote - 1; i >= 0; i--)
        {
            if (s[i] == '"' && (i == 0 || s[i - 1] != '\\'))
            {
                return i;
            }
        }

        return -1;
    }
}
