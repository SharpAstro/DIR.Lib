using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DIR.Lib.Html
{
    /// <summary>A place in the HTML (or a linked stylesheet): the file (null for the HTML document), and 1-based line and column.</summary>
    public readonly record struct HtmlSourcePosition(string? File, int Line, int Column);

    /// <summary>A screen the translation declares: its id and where the id is written.</summary>
    public readonly record struct HtmlScreenName(string Id, HtmlSourcePosition Position);

    /// <summary>A call the translation can raise (<c>call:name</c>): its name and where it first appears (the onclick, or the button id).</summary>
    public readonly record struct HtmlCallName(string Name, HtmlSourcePosition Position);

    /// <summary>The kind of control a state name is bound to.</summary>
    public enum HtmlBindKind
    {
        /// <summary>A checkbox: a flag.</summary>
        Checkbox,
        /// <summary>A text input: a string.</summary>
        Text,
        /// <summary>A <c>role="switch"</c> checkbox: a flag.</summary>
        Switch,
        /// <summary>A select or a radio group: the chosen option, a string.</summary>
        Choice,
        /// <summary>A range input: a number.</summary>
        Number,
    }

    /// <summary>A state name bound by a control (<c>name</c> attribute), its control kind and where the name is first written for that kind.</summary>
    public readonly record struct HtmlBindName(string Name, HtmlBindKind Kind, HtmlSourcePosition Position);

    /// <summary>The result of <see cref="HtmlPrototype.Translate"/>: the prototype JSON, or the problems that stopped it,
    /// and the map from each emitted JSON path back to the HTML it came from.</summary>
    public sealed class HtmlTranslation
    {
        private readonly Dictionary<string, HtmlSourcePosition> _sources;

        internal HtmlTranslation(string? json, IReadOnlyList<HtmlProblem> problems, Dictionary<string, HtmlSourcePosition> sources,
            IReadOnlyList<HtmlScreenName>? screens = null, IReadOnlyList<HtmlCallName>? calls = null, IReadOnlyList<HtmlBindName>? binds = null)
        {
            Screens = screens ?? new HtmlScreenName[0];
            Calls = calls ?? new HtmlCallName[0];
            Binds = binds ?? new HtmlBindName[0];
            Json = json;
            Problems = problems;
            _sources = sources;
        }

        /// <summary>The prototype document, or null when there are problems.</summary>
        public string? Json { get; }

        public IReadOnlyList<HtmlProblem> Problems { get; }

        /// <summary>Each screen id in document order, the entry screen first ("main" for a body with no sections).</summary>
        public IReadOnlyList<HtmlScreenName> Screens { get; }

        /// <summary>Each distinct call name, at its first use, in document order.</summary>
        public IReadOnlyList<HtmlCallName> Calls { get; }

        /// <summary>Each state name bound by a control, one entry per name and kind; a name bound by two kinds appears twice.</summary>
        public IReadOnlyList<HtmlBindName> Binds { get; }

        /// <summary>Where the JSON at <paramref name="jsonPath"/> (as the loader reports it, for example
        /// <c>$.screens[0].root.children[1].text</c>) came from, by the longest emitted path that is a prefix of it.</summary>
        public bool TryGetSource(string jsonPath, out HtmlSourcePosition position)
        {
            var p = jsonPath;
            while (true)
            {
                if (_sources.TryGetValue(p, out position))
                {
                    return true;
                }

                var cut = Math.Max(p.LastIndexOf('.'), p.LastIndexOf('['));
                if (cut <= 0)
                {
                    position = default;
                    return false;
                }

                p = p.Substring(0, cut);
            }
        }
    }

    /// <summary>Turns the first HTML and CSS subset of #369 into prototype JSON (the format of prototype-format.md). Every
    /// element, attribute and property value outside the subset is a problem at its line and column; nothing is dropped silently.</summary>
    public static class HtmlPrototype
    {
        public static HtmlTranslation Translate(string html, Func<string, string?>? stylesheet = null)
        {
            var doc = HtmlDocument.Load(html, stylesheet);
            var t = new Translator(doc);
            return t.Run();
        }

        /// <summary>Translates one screen per file: the body is the screen's root. <see cref="HtmlTranslation.Json"/> is one
        /// screen object <c>{"id","title","root"}</c> and the source map is keyed from <c>$</c> as that object
        /// (<c>$.root.children[0]</c>), so a host that places it at <c>$.screens[i]</c> strips that prefix before
        /// <see cref="HtmlTranslation.TryGetSource"/>. The body needs no width or height (the host's header holds the size, and
        /// one on the body is a problem); a <c>section</c> with <c>data-screen</c> is a problem; <paramref name="id"/> follows the
        /// id rule; the title is the head's <c>&lt;title&gt;</c> text, else the id. A <c>goto:</c> cannot be checked against
        /// screens in other files: the host's <c>Prototype.Load</c> of the assembled document checks it, and the host maps the
        /// problem back through this map.</summary>
        public static HtmlTranslation TranslateScreen(string html, string id, Func<string, string?>? stylesheet = null)
        {
            var doc = HtmlDocument.Load(html, stylesheet);
            var t = new Translator(doc) { ScreenId = id };
            return t.Run();
        }

        /// <summary>The elements the translator accepts, with the attributes each reads beyond <c>id</c>, <c>class</c> and
        /// <c>style</c>, which every element takes. <c>html</c>, <c>head</c>, <c>title</c>, <c>meta</c>, <c>style</c> and
        /// <c>link</c> are furniture, not nodes, and are in <see cref="Furniture"/>. Held to <c>html-for-ui.md</c> by a test.</summary>
        internal static readonly Dictionary<string, string[]> Elements = new Dictionary<string, string[]>
        {
            ["body"] = new string[0],
            ["div"] = new[] { "role", "data-style" },
            ["section"] = new[] { "data-screen" },
            ["header"] = new string[0],
            ["footer"] = new string[0],
            ["nav"] = new string[0],
            ["main"] = new string[0],
            ["p"] = new string[0],
            ["span"] = new string[0],
            ["label"] = new[] { "for" },
            ["h1"] = new string[0],
            ["h2"] = new string[0],
            ["h3"] = new string[0],
            ["button"] = new[] { "onclick" },
            ["a"] = new[] { "href" },
            ["img"] = new[] { "src", "width", "height", "alt" },
            ["input"] = new[] { "type", "name", "placeholder", "role", "min", "max", "value" },
            ["select"] = new[] { "name" },
            ["option"] = new[] { "value" },
            ["progress"] = new[] { "value", "max" },
            ["canvas"] = new[] { "width", "height" },
            ["i"] = new[] { "data-icon" },
            ["pre"] = new[] { "data-markdown" },
            ["dialog"] = new[] { "open", "data-dismiss" },
            ["table"] = new string[0],
            ["thead"] = new string[0],
            ["tbody"] = new string[0],
            ["tr"] = new string[0],
            ["th"] = new string[0],
            ["td"] = new string[0],
        };

        /// <summary>The attributes every element takes besides <c>id</c>, <c>class</c> and <c>style</c>. Held to
        /// <c>html-for-ui.md</c> by a test.</summary>
        internal static readonly string[] GlobalAttributes = { "data-action", "data-double-action", "data-when", "data-selected-when", "title", "data-dock", "data-side" };

        /// <summary>The names of <c>IconKind</c> in DIR.Lib, which this assembly cannot reference; held equal by a test.</summary>
        internal static readonly string[] IconNames =
        {
            "Grid", "CaretUp", "CaretDown", "CaretLeft", "CaretRight", "Plus", "Minus", "List", "Auto", "ThemeSystem", "ThemeLight",
            "ThemeDark", "Search", "Pan", "IBeam", "Check", "Bell", "Info", "Warning", "Error", "Success", "Close", "Pin", "PinFilled",
            "OpenInPage", "CompareSideBySide", "CompareOverlay", "CompareSlider", "CompareChanges", "Spinner", "Desktop", "Laptop",
            "Tablet", "Phone", "Terminal", "Rotate", "Pointer", "Copy", "Help", "Refresh", "Link", "OpenInWindow", "Log", "Canvas",
            "Night", "InPlay", "Everything",
        };

        /// <summary>The elements that are document furniture: read, and never a node.</summary>
        internal static readonly string[] Furniture = { "html", "head", "title", "meta", "style", "link" };

        /// <summary>The node kinds the translator can emit, and the properties each can carry beyond <see cref="CommonProperties"/>.
        /// Held to <c>PrototypeVocabulary</c> by a test.</summary>
        internal static readonly Dictionary<string, string[]> EmittedKinds = new Dictionary<string, string[]>
        {
            ["vstack"] = new[] { "gap", "align", "justify" },
            ["hstack"] = new[] { "gap", "align", "justify" },
            ["text"] = new[] { "text", "fontSize", "color", "align", "weight", "face" },
            ["button"] = new[] { "text", "style" },
            ["image"] = new[] { "source" },
            ["checkbox"] = new[] { "label" },
            ["switch"] = new[] { "label" },
            ["dropdown"] = new[] { "options", "label" },
            ["slider"] = new[] { "min", "max", "color" },
            ["progress"] = new[] { "value", "label", "color", "track" },
            ["buttonGroup"] = new[] { "options" },
            ["segmented"] = new[] { "options" },
            ["tabs"] = new[] { "options" },
            ["table"] = new[] { "columns", "columnWidths" },
            ["tableRow"] = new string[0],
            ["textInput"] = new[] { "placeholder", "fontSize" },
            ["spacer"] = new string[0],
            ["box"] = new[] { "color" },
            ["fill"] = new[] { "minWidth", "minHeight" },
            ["icon"] = new[] { "icon", "iconSize", "color" },
            ["markdown"] = new[] { "source" },
            ["grid"] = new[] { "gap", "columns" },
            ["wrap"] = new[] { "gap", "vertical" },
            ["dock"] = new string[0],
            ["overlay"] = new string[0],
            ["modal"] = new[] { "open" },
        };

        /// <summary>The properties any emitted node can carry besides its kind and kind-specific ones, with "action", "bind" and "children".</summary>
        internal static readonly string[] CommonProperties =
        {
            "padding", "paddingY", "background", "border", "borderWidth", "borderRadius", "width", "height", "tooltip",
            "hoverBackground", "id", "action", "doubleAction", "when", "selectedWhen", "bind", "children", "side", "size",
        };

        /// <summary>The colour roles the translator accepts as var(--Role); a copy of the format's, held equal by a test.</summary>
        internal static string[] ColorRoles => CssValues.Roles;

        private sealed class TProp
        {
            public TProp(string name, string raw, Loc pos, string? subject = null)
            {
                Name = name;
                Raw = raw;
                Pos = pos;
                Subject = subject;
            }

            /// <summary>The attribute a goto problem is reported against ("href" when null).</summary>
            public string? Subject { get; }

            public string Name { get; }

            public string Raw { get; }

            public Loc Pos { get; }
        }

        private sealed class TNode
        {
            public TNode(string kind, Loc pos)
            {
                Kind = kind;
                Pos = pos;
            }

            public string Kind { get; set; }

            public Loc Pos { get; }

            public List<TProp> Props { get; } = new List<TProp>();

            public List<TNode> Children { get; } = new List<TNode>();

            public void Set(string name, string raw, Loc pos, string? subject = null)
            {
                Props.RemoveAll(p => p.Name == name);
                Props.Add(new TProp(name, raw, pos, subject));
            }

            public bool Has(string name) => Props.Any(p => p.Name == name);
        }

        private sealed class Translator
        {
            private static readonly string[] TextProps = { "color", "font-size", "font-weight", "font-family", "text-align" };
            private static readonly string[] FlexProps = { "flex-direction", "gap", "justify-content", "align-items" };

            private readonly HtmlDocument _doc;
            private readonly List<HtmlProblem> _problems = new List<HtmlProblem>();
            private readonly HashSet<string> _seen = new HashSet<string>();
            private readonly Dictionary<string, HtmlElement> _labels = new Dictionary<string, HtmlElement>();
            private readonly HashSet<HtmlElement> _consumed = new HashSet<HtmlElement>();
            private readonly HashSet<HtmlElement> _positionOk = new HashSet<HtmlElement>();
            private HtmlElement? _body;
            private readonly List<HtmlScreenName> _screenNames = new List<HtmlScreenName>();
            private readonly List<HtmlCallName> _callNames = new List<HtmlCallName>();
            private readonly List<HtmlBindName> _bindNames = new List<HtmlBindName>();

            public Translator(HtmlDocument doc)
            {
                _doc = doc;
            }

            /// <summary>Set by <see cref="TranslateScreen"/>: the body is one screen with this id.</summary>
            public string? ScreenId { get; set; }

            private string? ScreenDocument(HtmlElement body, Dictionary<string, HtmlSourcePosition> sources)
            {
                var id = ScreenId!;
                CheckAttrs(body);
                var map = new Dictionary<string, Loc> { ["$"] = body.Pos, ["$.id"] = body.Pos, ["$.title"] = body.Pos };
                if (!IsNodeId(id))
                {
                    Problem(body.Pos, "id", "screen id '" + id + "' may hold only letters, digits, '-' and '_'");
                }

                foreach (var name in new[] { "width", "height" })
                {
                    if (body.Style.TryGetValue(name, out var sv) && !sv.Inherited)
                    {
                        Problem(sv.Pos, name, "a screen file's <body> takes no " + name + ", the host's header holds the document size");
                    }
                }

                foreach (var s in body.Children.OfType<HtmlElement>().Where(e => e.Name == "section" && e.Attr("data-screen") != null))
                {
                    Problem(s.Pos, "section", "a screen file holds one screen, its body; sections are for a document of several screens");
                }

                var title = id;
                var head = _doc.Root.Descendants().FirstOrDefault(e => e.Name == "head");
                var titleEl = head?.Children.OfType<HtmlElement>().FirstOrDefault(e => e.Name == "title");
                if (titleEl != null)
                {
                    var text = string.Concat(titleEl.Children.OfType<HtmlText>().Select(x => x.Text)).Trim();
                    if (text.Length > 0)
                    {
                        title = text;
                        map["$.title"] = titleEl.Pos;
                    }
                }

                var root = Translate(body, null, true) ?? new TNode("vstack", body.Pos);
                root.Props.RemoveAll(p => p.Name == "width" || p.Name == "height");
                CheckNames(new List<(string id, Loc idPos, TNode root)> { (id, body.Pos, root) }, false);

                var sb = new StringBuilder();
                sb.Append("{\"id\":").Append(Str(id)).Append(",\"title\":").Append(Str(title)).Append(",\"root\":");
                WriteNode(sb, root, "$.root", map);
                sb.Append('}');
                foreach (var kv in map)
                {
                    sources[kv.Key] = new HtmlSourcePosition(kv.Value.File, kv.Value.Line, kv.Value.Column);
                }

                return sb.ToString();
            }

            public HtmlTranslation Run()
            {
                foreach (var p in _doc.Problems)
                {
                    AddProblem(p);
                }

                foreach (var label in _doc.Root.Descendants().Where(e => e.Name == "label"))
                {
                    var target = label.Attr("for")?.Value;
                    if (target != null && _doc.Root.Descendants().Any(e => e.Id == target && TakesLabel(e)))
                    {
                        if (!_labels.ContainsKey(target))
                        {
                            _labels[target] = label;
                        }

                        _consumed.Add(label);
                    }
                }

                foreach (var e in _doc.Root.Descendants())
                {
                    var side = e.Attr("data-side");
                    if (side != null && (e.Parent == null || e.Parent.Attr("data-dock") == null))
                    {
                        Problem(side.Pos, "data-side", "data-side is only valid on a direct child of an element with data-dock");
                    }

                    var dock = e.Attr("data-dock");
                    if (dock != null && !IsContainerName(e.Name))
                    {
                        Problem(dock.Pos, "data-dock", "data-dock is only valid on a block container (div, section, header, footer, nav, main)");
                    }
                }

                var sources = new Dictionary<string, HtmlSourcePosition>();
                string? json = null;
                _body = FindBody();
                if (_body != null)
                {
                    json = ScreenId != null ? ScreenDocument(_body, sources) : Document(_body, sources);
                }

                if (_problems.Count > 0)
                {
                    json = null;
                }

                return new HtmlTranslation(json, _problems, sources, _screenNames, _callNames, _bindNames);
            }

            /// <summary>The controls a <c>label for</c> can name: a checkbox or radio input. A select, a progress and a range
            /// keep their label as visible text, so a label pointed at one stays an ordinary text element.</summary>
            private static bool TakesLabel(HtmlElement e)
                => e.Name == "input" && (InputType(e) == "checkbox" || InputType(e) == "radio");

            private HtmlElement? FindBody()
            {
                HtmlElement? body = null;
                foreach (var top in _doc.Root.Children)
                {
                    if (top is HtmlText t)
                    {
                        if (!IsBlank(t.Text))
                        {
                            Problem(t.Pos, "text", "text outside <body>");
                        }

                        continue;
                    }

                    var el = (HtmlElement)top;
                    if (el.Name == "html")
                    {
                        foreach (var inner in el.Children)
                        {
                            if (inner is HtmlText it)
                            {
                                if (!IsBlank(it.Text))
                                {
                                    Problem(it.Pos, "text", "text outside <body>");
                                }

                                continue;
                            }

                            var ie = (HtmlElement)inner;
                            if (ie.Name == "head")
                            {
                                foreach (var h in ie.Children.OfType<HtmlElement>().Where(h => !IsFurniture(h.Name)))
                                {
                                    Problem(h.Pos, h.Name, "element <" + h.Name + "> is not supported in <head>");
                                }
                            }
                            else if (ie.Name == "body")
                            {
                                body = TakeBody(body, ie);
                            }
                            else if (!IsFurniture(ie.Name))
                            {
                                Problem(ie.Pos, ie.Name, "element <" + ie.Name + "> is not supported here, only <head> and <body>");
                            }
                        }
                    }
                    else if (el.Name == "body")
                    {
                        body = TakeBody(body, el);
                    }
                    else if (!IsFurniture(el.Name))
                    {
                        Problem(el.Pos, el.Name, "element <" + el.Name + "> is not supported outside <body>");
                    }
                }

                if (body == null)
                {
                    Problem(new Loc(null, 1, 1), "body", "the document has no <body>");
                }

                return body;
            }

            private HtmlElement TakeBody(HtmlElement? have, HtmlElement found)
            {
                if (have != null)
                {
                    Problem(found.Pos, "body", "a second <body>");
                    return have;
                }

                return found;
            }

            private static bool IsContainerName(string n) => n == "div" || n == "section" || n == "header" || n == "footer" || n == "nav" || n == "main" || n == "body";

            private static bool IsFurniture(string name) => name == "head" || name == "title" || name == "meta" || name == "style" || name == "link";

            private string? Document(HtmlElement body, Dictionary<string, HtmlSourcePosition> sources)
            {
                CheckAttrs(body);
                var map = new Dictionary<string, Loc>();
                map["$"] = body.Pos;
                var width = BodySize(body, "width", out var wRaw, out var wPos);
                var height = BodySize(body, "height", out var hRaw, out var hPos);
                map["$.width"] = wPos;
                map["$.height"] = hPos;

                var screens = new List<(string id, string title, TNode root, Loc pos, Loc idPos, Loc titlePos)>();
                var sections = body.Children.OfType<HtmlElement>().Where(e => e.Name == "section" && e.Attr("data-screen") != null).ToList();
                if (sections.Count > 0)
                {
                    foreach (var child in body.Children)
                    {
                        if (child is HtmlText t)
                        {
                            if (!IsBlank(t.Text))
                            {
                                Problem(t.Pos, "text", "the body mixes screen sections with other content");
                            }
                        }
                        else if (child is HtmlElement e && !sections.Contains(e) && !IsFurniture(e.Name))
                        {
                            Problem(e.Pos, e.Name, "the body mixes screen sections with other content");
                        }
                    }

                    foreach (var kv in body.Style)
                    {
                        if (kv.Value.Inherited || kv.Key == "width" || kv.Key == "height" || kv.Key == "box-sizing" || Array.IndexOf(TextProps, kv.Key) >= 0)
                        {
                            continue;
                        }

                        Problem(kv.Value.Pos, kv.Key, "property '" + kv.Key + "' on <body> has no effect when the body holds screens, put it on the section");
                    }

                    foreach (var s in sections)
                    {
                        var idAttr = s.Attr("id");
                        var dataScreen = s.Attr("data-screen")!;
                        var id = idAttr?.Value ?? "";
                        if (idAttr == null || !HasValue(idAttr))
                        {
                            Problem(s.Pos, "section", "a screen section needs an id");
                            id = "";
                        }
                        else if (!IsNodeId(id))
                        {
                            Problem(idAttr.ValuePos, "id", "screen id '" + id + "' may hold only letters, digits, '-' and '_'");
                        }

                        var root = Translate(s, null, true) ?? new TNode("vstack", s.Pos);
                        var title = dataScreen.HasValue && dataScreen.Value.Trim().Length > 0 ? dataScreen.Value.Trim() : id;
                        screens.Add((id, title, root, s.Pos, idAttr?.Pos ?? s.Pos, dataScreen.Pos));
                    }
                }
                else
                {
                    var root = Translate(body, null, true) ?? new TNode("vstack", body.Pos);
                    root.Props.RemoveAll(p => p.Name == "width" || p.Name == "height");
                    screens.Add(("main", "main", root, body.Pos, body.Pos, body.Pos));
                }

                CheckNames(screens.Select(x => (x.id, x.idPos, x.root)).ToList());

                var sb = new StringBuilder();
                sb.Append("{\"width\":").Append(wRaw).Append(",\"height\":").Append(hRaw);
                sb.Append(",\"entry\":").Append(Str(screens[0].id)).Append(",\"screens\":[");
                map["$.entry"] = screens[0].pos;
                map["$.screens"] = body.Pos;
                for (var i = 0; i < screens.Count; i++)
                {
                    var s = screens[i];
                    var path = "$.screens[" + i.ToString(CultureInfo.InvariantCulture) + "]";
                    if (i > 0)
                    {
                        sb.Append(',');
                    }

                    sb.Append("{\"id\":").Append(Str(s.id)).Append(",\"title\":").Append(Str(s.title)).Append(",\"root\":");
                    map[path] = s.pos;
                    map[path + ".id"] = s.idPos;
                    map[path + ".title"] = s.titlePos;
                    WriteNode(sb, s.root, path + ".root", map);
                    sb.Append('}');
                }

                sb.Append("]}");
                _ = width;
                _ = height;
                foreach (var kv in map)
                {
                    sources[kv.Key] = new HtmlSourcePosition(kv.Value.File, kv.Value.Line, kv.Value.Column);
                }

                return sb.ToString();
            }

            private static HtmlSourcePosition Pos(Loc l) => new HtmlSourcePosition(l.File, l.Line, l.Column);

            /// <summary>Collects the names generated code is typed from and reports the checks Prototype.Load would
            /// otherwise fail at run time: a duplicate screen id, a goto to no screen, a screen no goto reaches, an id used twice on one screen.</summary>
            private void CheckNames(List<(string id, Loc idPos, TNode root)> screens, bool checkGotos = true)
            {
                var ids = new HashSet<string>();
                foreach (var (id, idPos, _) in screens)
                {
                    if (id.Length == 0)
                    {
                        continue;
                    }

                    if (!ids.Add(id))
                    {
                        Problem(idPos, "id", "duplicate screen id '" + id + "'");
                    }
                    else
                    {
                        _screenNames.Add(new HtmlScreenName(id, Pos(idPos)));
                    }
                }

                var callSeen = new HashSet<string>();
                var bindSeen = new HashSet<string>();
                var edges = new Dictionary<string, List<string>>();
                var gotos = new List<(string target, Loc pos, string subject)>();
                foreach (var (id, _, root) in screens)
                {
                    var nodeIds = new HashSet<string>();
                    if (!edges.TryGetValue(id, out var from))
                    {
                        from = new List<string>();
                        edges[id] = from;
                    }

                    Walk(root);

                    void Walk(TNode n)
                    {
                        foreach (var p in n.Props)
                        {
                            var raw = p.Raw.Length >= 2 ? p.Raw.Substring(1, p.Raw.Length - 2) : p.Raw;
                            if (p.Name == "id")
                            {
                                if (!nodeIds.Add(raw))
                                {
                                    Problem(p.Pos, "id", "duplicate id '" + raw + "' on this screen");
                                }
                            }
                            else if ((p.Name == "action" || p.Name == "doubleAction") && raw.StartsWith("goto:", StringComparison.Ordinal))
                            {
                                var target = raw.Substring(5);
                                from.Add(target);
                                gotos.Add((target, p.Pos, p.Subject ?? "href"));
                            }
                            else if ((p.Name == "action" || p.Name == "doubleAction") && raw.StartsWith("call:", StringComparison.Ordinal))
                            {
                                var name = raw.Substring(5);
                                if (callSeen.Add(name))
                                {
                                    _callNames.Add(new HtmlCallName(name, Pos(p.Pos)));
                                }
                            }
                            else if (p.Name == "bind")
                            {
                                var kind = n.Kind == "checkbox" ? HtmlBindKind.Checkbox
                                    : n.Kind == "switch" ? HtmlBindKind.Switch
                                    : n.Kind == "slider" ? HtmlBindKind.Number
                                    : n.Kind == "dropdown" || n.Kind == "buttonGroup" || n.Kind == "segmented" || n.Kind == "tabs" ? HtmlBindKind.Choice
                                    : HtmlBindKind.Text;
                                if (bindSeen.Add(kind + "|" + raw))
                                {
                                    _bindNames.Add(new HtmlBindName(raw, kind, Pos(p.Pos)));
                                }
                            }
                        }

                        foreach (var c in n.Children)
                        {
                            Walk(c);
                        }
                    }
                }

                foreach (var (target, pos, subject) in gotos)
                {
                    if (checkGotos && !ids.Contains(target))
                    {
                        Problem(pos, subject, "the link names screen '" + target + "', which does not exist");
                    }
                }

                if (screens.Count > 1 && screens[0].id.Length > 0)
                {
                    var reached = new HashSet<string> { screens[0].id };
                    var queue = new Queue<string>();
                    queue.Enqueue(screens[0].id);
                    while (queue.Count > 0)
                    {
                        foreach (var t in edges[queue.Dequeue()])
                        {
                            if (ids.Contains(t) && reached.Add(t))
                            {
                                queue.Enqueue(t);
                            }
                        }
                    }

                    var reportedUnreached = new HashSet<string>();
                    foreach (var (id, idPos, _) in screens)
                    {
                        if (id.Length > 0 && !reached.Contains(id) && reportedUnreached.Add(id))
                        {
                            Problem(idPos, "id", "screen '" + id + "' cannot be reached from entry '" + screens[0].id + "' by a link");
                        }
                    }
                }
            }

            private double BodySize(HtmlElement body, string name, out string raw, out Loc pos)
            {
                raw = "0";
                pos = body.Pos;
                if (!body.Style.TryGetValue(name, out var sv) || sv.Inherited)
                {
                    Problem(body.Pos, "body", "<body> needs a " + name + " in px, which is the document's " + name);
                    return 0;
                }

                pos = sv.Pos;
                if (!Len(sv, out var px) || px <= 0)
                {
                    if (px <= 0 && sv.Text.Trim().ToLowerInvariant() != "auto")
                    {
                        Problem(sv.ValuePos, name, "the document " + name + " must be greater than zero");
                    }
                    else if (sv.Text.Trim().ToLowerInvariant() == "auto")
                    {
                        Problem(sv.ValuePos, name, "the document " + name + " must be in px, not auto");
                    }

                    return 0;
                }

                raw = Num(px);
                return px;
            }

            // ---------- elements ----------

            private TNode? Translate(HtmlElement el, string? parentAxis, bool screenRoot = false)
            {
                switch (el.Name)
                {
                    case "div": case "section": case "header": case "footer": case "nav": case "main":
                        return Container(el, parentAxis, screenRoot);
                    case "body" when el == _body:
                        return Container(el, parentAxis, true);
                    case "p": case "span": case "label": case "h1": case "h2": case "h3":
                        return TextElement(el, parentAxis);
                    case "button":
                        return Button(el, parentAxis, false);
                    case "a":
                        return Button(el, parentAxis, true);
                    case "img":
                        return Image(el, parentAxis);
                    case "input":
                        return Input(el, parentAxis);
                    case "select":
                        return Select(el, parentAxis);
                    case "progress":
                        return Progress(el, parentAxis);
                    case "canvas":
                        return Canvas(el, parentAxis);
                    case "i":
                        return Icon(el, parentAxis);
                    case "pre":
                        return Markdown(el, parentAxis);
                    case "dialog":
                        Problem(el.Pos, "dialog", "<dialog> is supported only as the second and last child of a container with one other child (a modal)");
                        return null;
                    case "table":
                        return Table(el, parentAxis);
                    case "thead": case "tbody": case "tr":
                        Problem(el.Pos, el.Name, "<" + el.Name + "> is supported only inside a <table>");
                        return null;
                    case "th": case "td":
                        Problem(el.Pos, el.Name, "<" + el.Name + "> is supported only inside a table's <tr>");
                        return null;
                    default:
                        Problem(el.Pos, el.Name, "element <" + el.Name + "> is not supported");
                        return null;
                }
            }

            private TNode? Container(HtmlElement el, string? parentAxis, bool screenRoot)
            {
                var group = IsRadioGroup(el);
                CheckAttrs(el, screenRoot && el.Name == "section" ? new[] { "data-screen" } : el.Name == "dialog" ? new[] { "open", "data-dismiss" }
                    : group ? new[] { "role", "data-style" } : new string[0], screenRoot);
                if (group)
                {
                    return RadioGroup(el, parentAxis);
                }

                var form = FormOf(el);
                if (form != null)
                {
                    return Special(el, form, parentAxis, screenRoot);
                }

                if (!screenRoot && el.Name == "div" && el.Children.All(c => c is HtmlText bt && IsBlank(bt.Text))
                    && !(el.Style.TryGetValue("display", out var dsp) && (dsp.Text.Trim().ToLowerInvariant() == "flex" || dsp.Text.Trim().ToLowerInvariant() == "grid")))
                {
                    return Spacer(el, parentAxis);
                }

                if (el.Children.OfType<HtmlText>().Any(t => !IsBlank(t.Text)) && !el.Children.OfType<HtmlElement>().Any(c => !IsFurniture(c.Name)))
                {
                    var tn = new TNode("text", el.Pos);
                    SetText(tn, el);
                    Finish(tn, el, parentAxis, false, TextMode.Emit, !screenRoot || el.Name == "body");
                    return tn;
                }

                var node = new TNode("vstack", el.Pos);
                var axis = Layout(node, el, true);
                var firstText = true;
                foreach (var child in el.Children)
                {
                    if (child is HtmlText t)
                    {
                        if (!IsBlank(t.Text) && firstText)
                        {
                            firstText = false;
                            Problem(t.Pos, "text", "text beside element children is not supported (inline formatting beyond runs of text)");
                        }

                        continue;
                    }

                    var c = (HtmlElement)child;
                    if (IsFurniture(c.Name) || _consumed.Contains(c))
                    {
                        continue;
                    }

                    var cn = Translate(c, axis);
                    if (cn != null)
                    {
                        if (StretchesAcross(el, node, axis, c, cn))
                        {
                            cn.Set("width", "\"star\"", c.Pos);
                            // Stretched, a control still counts its browser width toward a content-sized parent.
                            var floor = cn.Kind switch
                            {
                                "slider" => RangeWidth,
                                "textInput" => TextInputWidth,
                                "progress" => ProgressWidth,
                                _ => 0d,
                            };
                            if (floor > 0)
                            {
                                cn.Set("minWidth", Num(floor), c.Pos);
                            }
                        }
                        else if (node.Kind != "grid" && !cn.Has("width"))
                        {
                            var intrinsic = cn.Kind switch
                            {
                                "slider" => Num(RangeWidth),
                                "textInput" => Num(TextInputWidth),
                                "progress" => Num(ProgressWidth),
                                "dropdown" => "\"auto\"",
                                _ => null,
                            };
                            if (intrinsic != null)
                            {
                                cn.Set("width", intrinsic, c.Pos);
                            }
                        }

                        node.Children.Add(cn);
                    }
                }

                Finish(node, el, parentAxis, true, TextMode.Inherit, !screenRoot || el.Name == "body");
                return node;
            }

            // Edge's default widths at 14 px, in design units: a control not stretched across its parent keeps these.
            private const double RangeWidth = 130;
            private const double TextInputWidth = 170;
            private const double ProgressWidth = 160;

            private static readonly HashSet<string> BlockLevel = new HashSet<string> { "div", "section", "header", "footer", "nav", "main", "p", "h1", "h2", "h3", "pre", "table" };

            /// <summary>CSS stretches a child across a flex column (align-items defaults to stretch) and a block-level child of
            /// block flow; an inline-level child keeps its own width. A wrap, grid, dock, overlay and modal never need it.</summary>
            private static bool StretchesAcross(HtmlElement parent, TNode parentNode, string? axis, HtmlElement child, TNode cn)
            {
                // These draw their own box or text at the left of whatever width they get (a link's text, an icon's glyph, a
                // switch's track, a segmented track's segments), or distort (an image), unlike the browser's stretched element.
                if (cn.Kind == "icon" || cn.Kind == "image" || cn.Kind == "checkbox" || cn.Kind == "switch" || cn.Kind == "buttonGroup"
                    || cn.Kind == "segmented" || cn.Kind == "canvas" || cn.Kind == "fill" || cn.Kind == "button" && cn.Props.Any(p => p.Name == "style" && p.Raw == "\"link\""))
                {
                    return false;
                }

                if (cn.Has("width") || cn.Kind == "dock" || cn.Kind == "overlay" || cn.Kind == "modal")
                {
                    return false;
                }

                if (axis == "column")
                {
                    if (parent.Style.TryGetValue("align-items", out var a))
                    {
                        var v = a.Text.Trim().ToLowerInvariant();
                        return v == "stretch";
                    }

                    return true;
                }

                return axis == null && parentNode.Kind == "vstack" && BlockLevel.Contains(child.Name);
            }

            private TNode? TextElement(HtmlElement el, string? parentAxis)
            {
                CheckAttrs(el, el.Name == "label" ? new[] { "for" } : new string[0]);
                if (el.Name == "label")
                {
                    var wrappedRadio = el.Children.OfType<HtmlElement>().FirstOrDefault(c => c.Name == "input" && InputType(c) == "radio");
                    if (wrappedRadio != null)
                    {
                        Problem(wrappedRadio.Pos, "input", RadioOutside);
                        return null;
                    }

                    var wrapped = el.Children.OfType<HtmlElement>().FirstOrDefault(c => c.Name == "input" && InputType(c) == "checkbox");
                    if (wrapped != null)
                    {
                        var sb = new StringBuilder();
                        foreach (var child in el.Children)
                        {
                            if (child is HtmlText t)
                            {
                                sb.Append(t.Text);
                            }
                            else if (child != wrapped)
                            {
                                Problem(((HtmlElement)child).Pos, ((HtmlElement)child).Name, "only text and the control may sit in a label around a checkbox or a switch");
                            }
                        }

                        var cb = Checkbox(wrapped, parentAxis, Collapse(sb.ToString()), FirstTextPos(el));
                        if (cb != null)
                        {
                            ApplyCommon(cb, el, parentAxis);
                            ApplyGlobals(cb, el);
                        }

                        return cb;
                    }
                }

                var offending = el.Children.OfType<HtmlElement>().FirstOrDefault();
                if (offending != null)
                {
                    Problem(offending.Pos, offending.Name, "<" + offending.Name + "> inside <" + el.Name + "> is not supported (inline formatting beyond runs of text)");
                    return null;
                }

                var tn = new TNode("text", el.Pos);
                SetText(tn, el);
                if (el.Name == "h1" || el.Name == "h2" || el.Name == "h3")
                {
                    tn.Set("fontSize", Num(el.Name == "h1" ? 28 : el.Name == "h2" ? 22 : 18), el.Pos);
                    tn.Set("weight", "\"bold\"", el.Pos);
                }

                Finish(tn, el, parentAxis, false, TextMode.Emit, true);
                return tn;
            }

            private TNode? Button(HtmlElement el, string? parentAxis, bool link)
            {
                CheckAttrs(el, link ? new[] { "href" } : new[] { "onclick" });
                var tn = new TNode("button", el.Pos);
                var offending = el.Children.OfType<HtmlElement>().FirstOrDefault();
                if (offending != null)
                {
                    Problem(offending.Pos, offending.Name, "<" + offending.Name + "> inside <" + el.Name + "> is not supported, a button holds text only");
                }

                SetText(tn, el);
                if (link)
                {
                    tn.Set("style", "\"link\"", el.Pos);
                    var href = el.Attr("href");
                    if (el.Attr("data-action") != null)
                    {
                        // the action comes from data-action (ApplyGlobals); a href beside it is reported there
                    }
                    else if (href == null || !href.HasValue)
                    {
                        Problem(el.Pos, "a", "<a> needs an href='#screen'");
                    }
                    else if (href.Value.Length > 1 && href.Value[0] == '#' && IsNodeId(href.Value.Substring(1)))
                    {
                        tn.Set("action", Str("goto:" + href.Value.Substring(1)), href.Pos);
                    }
                    else
                    {
                        Problem(href.ValuePos, "href", "href '" + href.Value + "' is not supported, only '#screen' links");
                    }
                }
                else
                {
                    var onclick = el.Attr("onclick");
                    if (el.Attr("data-action") != null)
                    {
                        // data-action wins over onclick's call and the id's fallback; ApplyGlobals reports the clash with onclick
                    }
                    else if (onclick != null)
                    {
                        if (IsNodeId(onclick.Value))
                        {
                            tn.Set("action", Str("call:" + onclick.Value), onclick.Pos);
                        }
                        else
                        {
                            Problem(onclick.ValuePos, "onclick", "onclick '" + onclick.Value + "' is not a call name (letters, digits, '-' and '_')");
                        }
                    }
                    else if (el.Id != null && IsNodeId(el.Id))
                    {
                        tn.Set("action", Str("call:" + el.Id), el.Attr("id")!.Pos);
                    }
                }

                Finish(tn, el, parentAxis, false, TextMode.Themed, true);
                return tn;
            }

            private TNode? Image(HtmlElement el, string? parentAxis)
            {
                CheckAttrs(el, new[] { "src", "width", "height", "alt" });
                var tn = new TNode("image", el.Pos);
                var src = el.Attr("src");
                if (src == null || src.Value.Length == 0)
                {
                    Problem(el.Pos, "img", "<img> needs a src");
                }
                else
                {
                    tn.Set("source", Str(src.Value), src.Pos);
                }

                foreach (var dim in new[] { "width", "height" })
                {
                    var a = el.Attr(dim);
                    if (a == null)
                    {
                        continue;
                    }

                    var text = a.Value.Trim().ToLowerInvariant();
                    if (text.EndsWith("px", StringComparison.Ordinal))
                    {
                        text = text.Substring(0, text.Length - 2);
                    }

                    if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var px) && px >= 0 && !double.IsInfinity(px) && text.Length > 0 && char.IsDigit(text[text.Length - 1]))
                    {
                        tn.Set(dim, Num(px), a.Pos);
                    }
                    else
                    {
                        Problem(a.ValuePos, dim, "image " + dim + " '" + a.Value + "' is not a number of px");
                    }
                }

                var alt = el.Attr("alt");
                if (alt != null && alt.Value.Length > 0)
                {
                    tn.Set("tooltip", Str(alt.Value), alt.Pos);
                }

                Finish(tn, el, parentAxis, false, TextMode.None, true);
                return tn;
            }

            private TNode? Spacer(HtmlElement el, string? parentAxis)
            {
                var tn = new TNode("spacer", el.Pos);
                Finish(tn, el, parentAxis, false, TextMode.None, true);
                var bg = tn.Props.FirstOrDefault(p => p.Name == "background");
                if (bg != null)
                {
                    tn.Kind = "box";
                    tn.Props.Remove(bg);
                    tn.Set("color", bg.Raw, bg.Pos);
                }

                return tn;
            }

            private TNode? Canvas(HtmlElement el, string? parentAxis)
            {
                CheckAttrs(el, new[] { "width", "height" });
                var tn = new TNode("fill", el.Pos);
                NoContent(el);
                foreach (var (attr, prop) in new[] { ("width", "minWidth"), ("height", "minHeight") })
                {
                    var a = el.Attr(attr);
                    if (a == null)
                    {
                        continue;
                    }

                    var text = a.Value.Trim();
                    if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var px) && px >= 0 && !double.IsInfinity(px)
                        && text.Length > 0 && char.IsDigit(text[text.Length - 1]))
                    {
                        tn.Set(prop, Num(px), a.Pos);
                    }
                    else
                    {
                        Problem(a.ValuePos, attr, "canvas " + attr + " '" + a.Value + "' is not a number of px");
                    }
                }

                Finish(tn, el, parentAxis, false, TextMode.None, true);
                return tn;
            }

            private TNode? Icon(HtmlElement el, string? parentAxis)
            {
                CheckAttrs(el, new[] { "data-icon" });
                var tn = new TNode("icon", el.Pos);
                NoContent(el);
                var icon = el.Attr("data-icon");
                if (icon == null || icon.Value.Length == 0)
                {
                    Problem(el.Pos, "i", "<i> needs data-icon, an icon name");
                }
                else if (Array.IndexOf(IconNames, icon.Value) < 0)
                {
                    Problem(icon.ValuePos, "data-icon", "unknown icon '" + icon.Value + "' (an IconKind name)");
                }
                else
                {
                    tn.Set("icon", Str(icon.Value), icon.Pos);
                }

                Finish(tn, el, parentAxis, false, TextMode.Icon, true);
                if (!tn.Has("iconSize"))
                {
                    // No declared or inherited font-size: the format's default text size, as the text beside it draws.
                    tn.Set("iconSize", Num(14), el.Pos);
                }

                return tn;
            }

            private TNode? Markdown(HtmlElement el, string? parentAxis)
            {
                CheckAttrs(el, new[] { "data-markdown" });
                var tn = new TNode("markdown", el.Pos);
                if (el.Attr("data-markdown") == null)
                {
                    Problem(el.Pos, "pre", "<pre> is supported only as <pre data-markdown>");
                }

                var offending = el.Children.OfType<HtmlElement>().FirstOrDefault();
                if (offending != null)
                {
                    Problem(offending.Pos, offending.Name, "<" + offending.Name + "> inside <pre data-markdown> is not supported, it holds the markdown text only");
                }

                var source = string.Concat(el.Children.OfType<HtmlText>().Select(t => t.Text));
                if (source.StartsWith("\r\n", StringComparison.Ordinal))
                {
                    source = source.Substring(2);
                }
                else if (source.StartsWith("\n", StringComparison.Ordinal))
                {
                    source = source.Substring(1);
                }

                tn.Set("source", Str(source), FirstTextPos(el));
                Finish(tn, el, parentAxis, false, TextMode.None, true);
                return tn;
            }

            /// <summary>An element that is a leaf holds nothing: any text or child is a problem at the first.</summary>
            private void NoContent(HtmlElement el)
            {
                foreach (var child in el.Children)
                {
                    if (child is HtmlText t)
                    {
                        if (!IsBlank(t.Text))
                        {
                            Problem(t.Pos, "text", "<" + el.Name + "> takes no content");
                            return;
                        }
                    }
                    else
                    {
                        var e = (HtmlElement)child;
                        Problem(e.Pos, e.Name, "<" + el.Name + "> takes no content");
                        return;
                    }
                }
            }

            private const string RadioOutside = "a radio is supported only inside a container with role=\"radiogroup\"";

            private TNode? Input(HtmlElement el, string? parentAxis)
            {
                var type = InputType(el);
                if (type == "checkbox")
                {
                    var (label, pos) = LabelFor(el);
                    return Checkbox(el, parentAxis, label, pos);
                }

                if (type == "range")
                {
                    return Range(el, parentAxis);
                }

                if (type == "radio")
                {
                    Problem(el.Pos, "input", RadioOutside);
                    return null;
                }

                if (type != "text")
                {
                    var typeAttr = el.Attr("type")!;
                    Problem(typeAttr.ValuePos, "input", "<input type='" + typeAttr.Value + "'> is not supported, only checkbox, radio, range and text");
                    return null;
                }

                CheckAttrs(el, new[] { "type", "name", "placeholder" });
                var tn = new TNode("textInput", el.Pos);
                var name = el.Attr("name");
                if (name != null)
                {
                    Bind(tn, name);
                }

                var ph = el.Attr("placeholder");
                if (ph != null)
                {
                    tn.Set("placeholder", Str(ph.Value), ph.Pos);
                }

                Finish(tn, el, parentAxis, false, TextMode.Input, true);
                return tn;
            }

            /// <summary>The text of the <c>label for</c> that names this control's id, and where it starts; null with none.</summary>
            private (string? label, Loc pos) LabelFor(HtmlElement el)
            {
                if (el.Id != null && _labels.TryGetValue(el.Id, out var l))
                {
                    var off = l.Children.OfType<HtmlElement>().FirstOrDefault();
                    if (off != null)
                    {
                        Problem(off.Pos, off.Name, "<" + off.Name + "> inside <label> is not supported (inline formatting beyond runs of text)");
                    }

                    return (Collapse(string.Concat(l.Children.OfType<HtmlText>().Select(t => t.Text))), FirstTextPos(l));
                }

                return (null, el.Pos);
            }

            private TNode? Checkbox(HtmlElement el, string? parentAxis, string? label, Loc labelPos)
            {
                var role = el.Attr("role");
                var isSwitch = role != null && role.Value.Trim() == "switch";
                if (role != null && !isSwitch)
                {
                    Problem(role.ValuePos, "role", "role '" + role.Value + "' is not supported on a checkbox, only role=\"switch\"");
                }

                CheckAttrs(el, new[] { "type", "name", "role" });
                var tn = new TNode(isSwitch ? "switch" : "checkbox", el.Pos);
                if (label == null)
                {
                    if (!isSwitch)
                    {
                        Problem(el.Pos, "input", "a checkbox needs a label: wrap it in a <label>, or point a <label for> at its id");
                    }
                }
                else
                {
                    tn.Set("label", Str(label), labelPos);
                }

                var name = el.Attr("name");
                if (name != null)
                {
                    Bind(tn, name);
                }

                Finish(tn, el, parentAxis, false, TextMode.None, true);
                return tn;
            }

            private TNode? Range(HtmlElement el, string? parentAxis)
            {
                CheckAttrs(el, new[] { "type", "name", "min", "max", "value" });
                var tn = new TNode("slider", el.Pos);
                var name = el.Attr("name");
                if (name != null)
                {
                    Bind(tn, name);
                }

                var bounds = new double[2];
                var have = new bool[2];
                var attrs = new HtmlAttribute?[2];
                for (var i = 0; i < 2; i++)
                {
                    var an = i == 0 ? "min" : "max";
                    var a = el.Attr(an);
                    attrs[i] = a;
                    if (a == null)
                    {
                        continue;
                    }

                    var text = a.Value.Trim();
                    if (text.Length > 0 && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.IsInfinity(v) && !double.IsNaN(v))
                    {
                        bounds[i] = v;
                        have[i] = true;
                        tn.Set(an, Num(v), a.Pos);
                    }
                    else
                    {
                        Problem(a.ValuePos, an, "range " + an + " '" + a.Value + "' is not a number");
                    }
                }

                // HTML's defaults are min 0 and max 100; an explicit bound must still leave a span to drag over.
                var lo = have[0] ? bounds[0] : 0d;
                var hi = have[1] ? bounds[1] : 100d;
                var spanOk = true;
                if ((have[0] || have[1]) && lo >= hi)
                {
                    spanOk = false;
                    var at = (have[1] ? attrs[1] : attrs[0])!;
                    Problem(at.ValuePos, at.Name, "range max must be greater than min (min " + Num(lo) + ", max " + Num(hi) + ")");
                }

                if (!have[0])
                {
                    tn.Set("min", Num(lo), el.Pos);
                }

                if (!have[1])
                {
                    tn.Set("max", Num(hi), el.Pos);
                }

                var va = el.Attr("value");
                if (va != null)
                {
                    var vt = va.Value.Trim();
                    if (vt.Length > 0 && double.TryParse(vt, NumberStyles.Float, CultureInfo.InvariantCulture, out var vv) && !double.IsInfinity(vv) && !double.IsNaN(vv))
                    {
                        if (spanOk && (vv < lo || vv > hi))
                        {
                            Problem(va.ValuePos, "value", "range value " + Num(vv) + " is outside min " + Num(lo) + " and max " + Num(hi));
                        }
                        else
                        {
                            tn.Set("value", Num(vv), va.Pos);
                        }
                    }
                    else
                    {
                        Problem(va.ValuePos, "value", "range value '" + va.Value + "' is not a number");
                    }
                }
                else if (spanOk)
                {
                    tn.Set("value", Num(lo + (hi - lo) / 2), el.Pos);
                }

                Finish(tn, el, parentAxis, false, TextMode.Fill, true);
                return tn;
            }

            private TNode? Select(HtmlElement el, string? parentAxis)
            {
                CheckAttrs(el, new[] { "name" });
                var tn = new TNode("dropdown", el.Pos);
                var name = el.Attr("name");
                if (name != null)
                {
                    Bind(tn, name);
                }

                var options = new List<string>();
                var first = el.Pos;
                var other = false;
                foreach (var child in el.Children)
                {
                    if (child is HtmlText t)
                    {
                        if (!IsBlank(t.Text) && !other)
                        {
                            other = true;
                            Problem(t.Pos, "text", "text beside the options of a <select> is not supported");
                        }

                        continue;
                    }

                    var c = (HtmlElement)child;
                    other = true;
                    if (c.Name != "option")
                    {
                        Problem(c.Pos, c.Name, "<" + c.Name + "> inside <select> is not supported, only <option>");
                        continue;
                    }

                    var selected = c.Attr("selected");
                    if (selected != null)
                    {
                        Problem(selected.Pos, "selected", "an option cannot be selected, the format has no initial value");
                    }

                    foreach (var a in c.Attributes)
                    {
                        if (a.Name != "selected" && a.Name != "value" && a.Name != "id" && a.Name != "class" && a.Name != "style")
                        {
                            Problem(a.Pos, a.Name, "attribute '" + a.Name + "' is not supported on <option>");
                        }
                    }

                    var text = OptionText(c, "option");
                    if (text == null)
                    {
                        continue;
                    }

                    var value = c.Attr("value");
                    if (value != null && value.Value != text)
                    {
                        Problem(value.ValuePos, "value", "an option's value '" + value.Value + "' must equal its text '" + text + "', the format has one string for both");
                    }

                    if (options.Count == 0)
                    {
                        first = FirstTextPos(c);
                    }

                    options.Add(text);
                }

                if (!other)
                {
                    Problem(el.Pos, "select", "a <select> needs at least one <option>");
                }
                else if (options.Count > 0)
                {
                    tn.Set("options", StrList(options), first);
                }

                Finish(tn, el, parentAxis, false, TextMode.None, true);
                return tn;
            }

            /// <summary>The collapsed text of an option; a problem and null when it holds elements or no text.</summary>
            private string? OptionText(HtmlElement el, string what)
            {
                var off = el.Children.OfType<HtmlElement>().FirstOrDefault();
                if (off != null)
                {
                    Problem(off.Pos, off.Name, "<" + off.Name + "> inside <" + el.Name + "> is not supported, it holds the " + what + " text only");
                    return null;
                }

                var text = Collapse(string.Concat(el.Children.OfType<HtmlText>().Select(t => t.Text)));
                if (text.Length == 0)
                {
                    Problem(el.Pos, el.Name, "<" + el.Name + "> has no text; its text is the " + what + "'s name");
                    return null;
                }

                return text;
            }

            private TNode? Progress(HtmlElement el, string? parentAxis)
            {
                CheckAttrs(el, new[] { "value", "max" });
                var tn = new TNode("progress", el.Pos);
                NoContent(el);
                var maxAttr = el.Attr("max");
                var max = 1d;
                var maxOk = true;
                if (maxAttr != null
                    && (!double.TryParse(maxAttr.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out max) || double.IsInfinity(max) || double.IsNaN(max) || max <= 0))
                {
                    Problem(maxAttr.ValuePos, "max", "progress max '" + maxAttr.Value + "' is not a number greater than zero");
                    maxOk = false;
                }

                var valueAttr = el.Attr("value");
                if (valueAttr == null)
                {
                    Problem(el.Pos, "progress", "a <progress> needs a value (an indeterminate bar is not supported)");
                }
                else if (!double.TryParse(valueAttr.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || double.IsInfinity(value) || double.IsNaN(value))
                {
                    Problem(valueAttr.ValuePos, "value", "progress value '" + valueAttr.Value + "' is not a number");
                }
                else if (maxOk)
                {
                    if (value < 0 || value > max)
                    {
                        Problem(valueAttr.ValuePos, "value", "progress value '" + valueAttr.Value + "' is not between 0 and its max " + Num(max));
                    }
                    else
                    {
                        tn.Set("value", Num(value / max), valueAttr.Pos);
                    }
                }

                Finish(tn, el, parentAxis, false, TextMode.Fill, true);
                // A progress has no common background: background and background-color are its track.
                var bg = tn.Props.FirstOrDefault(p => p.Name == "background");
                if (bg != null)
                {
                    tn.Props.Remove(bg);
                    tn.Set("track", bg.Raw, bg.Pos);
                }

                return tn;
            }

            private static bool IsRadioGroup(HtmlElement el)
            {
                var role = el.Attr("role");
                return role != null && role.Value.Trim() == "radiogroup" && IsContainerName(el.Name) && el.Name != "body" && el.Name != "section";
            }

            /// <summary>A container with role="radiogroup" holding radio inputs, each labelled: a buttonGroup, a segmented with
            /// data-style="segmented", or a tab strip (tabs) with data-style="tabs".</summary>
            private TNode? RadioGroup(HtmlElement el, string? parentAxis)
            {
                var style = el.Attr("data-style");
                var kind = "buttonGroup";
                if (style != null)
                {
                    var look = style.Value.Trim();
                    if (look == "segmented" || look == "tabs")
                    {
                        kind = look;
                    }
                    else
                    {
                        Problem(style.ValuePos, "data-style", "data-style '" + style.Value + "' is not segmented or tabs, the other looks of a radiogroup");
                    }
                }

                var tn = new TNode(kind, el.Pos);
                var dockAttr = el.Attr("data-dock");
                if (dockAttr != null)
                {
                    Problem(dockAttr.Pos, "data-dock", "a radiogroup cannot also be a dock");
                }

                Layout(tn, el, true, special: true);
                var options = new List<string>();
                var first = el.Pos;
                string? bindName = null;
                var other = false;
                foreach (var child in el.Children)
                {
                    if (child is HtmlText t)
                    {
                        if (!IsBlank(t.Text) && !other)
                        {
                            other = true;
                            Problem(t.Pos, "text", "a radiogroup holds only radio inputs and their labels, found text");
                        }

                        continue;
                    }

                    var c = (HtmlElement)child;
                    if (IsFurniture(c.Name))
                    {
                        continue;
                    }

                    other = true;
                    if (_consumed.Contains(c))
                    {
                        continue;
                    }

                    HtmlElement radio;
                    string text;
                    Loc textPos;
                    if (c.Name == "input" && InputType(c) == "radio")
                    {
                        radio = c;
                        var (l, lpos) = LabelFor(c);
                        if (l == null)
                        {
                            Problem(c.Pos, "input", "a radio needs a label: wrap it in a <label>, or point a <label for> at its id");
                            CheckRadio(c, null, ref bindName, tn);
                            continue;
                        }

                        text = l;
                        textPos = lpos;
                    }
                    else if (c.Name == "label" && c.Children.OfType<HtmlElement>().Any(x => x.Name == "input" && InputType(x) == "radio"))
                    {
                        CheckAttrs(c, new string[0]);
                        var radios = c.Children.OfType<HtmlElement>().Where(x => x.Name == "input" && InputType(x) == "radio").ToList();
                        radio = radios[0];
                        if (radios.Count > 1)
                        {
                            Problem(radios[1].Pos, "input", "a label wraps one radio");
                        }

                        var sb = new StringBuilder();
                        foreach (var lc in c.Children)
                        {
                            if (lc is HtmlText lt)
                            {
                                sb.Append(lt.Text);
                            }
                            else if (!radios.Contains((HtmlElement)lc))
                            {
                                Problem(((HtmlElement)lc).Pos, ((HtmlElement)lc).Name, "only text and the radio may sit in a label around a radio");
                            }
                        }

                        text = Collapse(sb.ToString());
                        textPos = FirstTextPos(c);
                        if (text.Length == 0)
                        {
                            Problem(radio.Pos, "input", "a radio needs a label: the label around it holds no text");
                            CheckRadio(radio, null, ref bindName, tn);
                            continue;
                        }
                    }
                    else
                    {
                        Problem(c.Pos, c.Name, "<" + c.Name + "> is not supported in a radiogroup, which holds only radio inputs and their labels");
                        continue;
                    }

                    if (CheckRadio(radio, text, ref bindName, tn))
                    {
                        if (options.Count == 0)
                        {
                            first = textPos;
                        }

                        options.Add(text);
                    }
                }

                if (!other)
                {
                    Problem(el.Pos, el.Name, "a radiogroup needs at least one radio input");
                }
                else if (options.Count > 0)
                {
                    tn.Set("options", StrList(options), first);
                }

                Finish(tn, el, parentAxis, true, TextMode.None, true);
                return tn;
            }

            /// <summary>Checks one radio of a group: its attributes, the shared name, no checked, value equal to its label (null: none to compare).</summary>
            private bool CheckRadio(HtmlElement radio, string? text, ref string? bindName, TNode group)
            {
                var ok = true;
                foreach (var a in radio.Attributes)
                {
                    if (a.Name == "checked")
                    {
                        Problem(a.Pos, "checked", "a radio cannot be checked, the format has no initial value");
                        ok = false;
                    }
                    else if (a.Name != "type" && a.Name != "name" && a.Name != "value" && a.Name != "id" && a.Name != "class" && a.Name != "style")
                    {
                        Problem(a.Pos, a.Name, "attribute '" + a.Name + "' is not supported on a radio in a group, put it on the radiogroup");
                        ok = false;
                    }
                }

                var name = radio.Attr("name");
                if (name == null)
                {
                    Problem(radio.Pos, "input", "a radio in a group needs the group's name, which is the bind");
                    ok = false;
                }
                else if (bindName == null)
                {
                    bindName = name.Value;
                    Bind(group, name);
                }
                else if (name.Value != bindName)
                {
                    Problem(name.ValuePos, "name", "name '" + name.Value + "' differs from the group's name '" + bindName + "', a radiogroup binds one name");
                    ok = false;
                }

                var value = radio.Attr("value");
                if (text != null && value != null && value.Value != text)
                {
                    Problem(value.ValuePos, "value", "a radio's value '" + value.Value + "' must equal its label '" + text + "', the format has one string for both");
                    ok = false;
                }

                return ok && text != null;
            }

            // ---------- tables ----------

            private static readonly string[] TableLayoutNames = { "display", "flex-direction", "gap", "justify-content", "align-items", "flex-wrap", "grid-template-columns" };

            /// <summary>A table: one header row of <c>th</c> cells (in a <c>thead</c>, or the table's first <c>tr</c>), whose
            /// texts are the columns and whose widths are the column widths, then rows of <c>td</c> cells (in a <c>tbody</c>, or
            /// directly in the table), each a <c>tableRow</c>.</summary>
            private TNode? Table(HtmlElement el, string? parentAxis)
            {
                CheckAttrs(el);
                TableLayout(el);
                var tn = new TNode("table", el.Pos);
                List<HtmlElement>? header = null;
                var rows = new List<HtmlElement>();
                var reported = false;
                foreach (var child in el.Children)
                {
                    if (child is HtmlText t)
                    {
                        if (!IsBlank(t.Text) && !reported)
                        {
                            reported = true;
                            Problem(t.Pos, "text", "a table holds rows, not text");
                        }

                        continue;
                    }

                    var c = (HtmlElement)child;
                    if (IsFurniture(c.Name))
                    {
                        continue;
                    }

                    switch (c.Name)
                    {
                        case "thead":
                            NoNode(c, false);
                            var headRows = TableRows(c);
                            if (header != null || rows.Count > 0)
                            {
                                Problem(c.Pos, "thead", "a table has one header row, before its rows");
                            }
                            else if (headRows.Count != 1)
                            {
                                Problem(c.Pos, "thead", "a <thead> holds one <tr>, the header row of <th> cells");
                            }

                            if (header == null && rows.Count == 0 && headRows.Count > 0)
                            {
                                header = HeaderCells(headRows[0]);
                            }

                            break;
                        case "tbody":
                            NoNode(c, true);
                            rows.AddRange(TableRows(c));
                            break;
                        case "tr":
                            if (header == null && rows.Count == 0 && Kids(c).Count > 0 && Kids(c).All(k => k.Name == "th"))
                            {
                                header = HeaderCells(c);
                            }
                            else
                            {
                                rows.Add(c);
                            }

                            break;
                        default:
                            Problem(c.Pos, c.Name, "<" + c.Name + "> is not supported in a table, which holds a header row of <th> cells and rows of <td> cells");
                            break;
                    }
                }

                if (header == null)
                {
                    Problem(el.Pos, "table", "a table needs a header row of <th> cells (in a <thead>, or as its first <tr>): their texts are its columns");
                }
                else if (header.Count == 0)
                {
                    Problem(el.Pos, "table", "the table's header row needs at least one <th> cell");
                }
                else
                {
                    Columns(tn, header);
                }

                foreach (var tr in rows)
                {
                    var rn = BodyRow(tr, header?.Count ?? -1);
                    if (rn != null)
                    {
                        tn.Children.Add(rn);
                    }
                }

                Finish(tn, el, parentAxis, true, TextMode.Inherit, true);
                return tn;
            }

            /// <summary>The <c>tr</c> elements of a <c>thead</c> or <c>tbody</c>; anything else in it is a problem.</summary>
            private List<HtmlElement> TableRows(HtmlElement group)
            {
                var rows = new List<HtmlElement>();
                var reported = false;
                foreach (var child in group.Children)
                {
                    if (child is HtmlText t)
                    {
                        if (!IsBlank(t.Text) && !reported)
                        {
                            reported = true;
                            Problem(t.Pos, "text", "a <" + group.Name + "> holds rows, not text");
                        }
                    }
                    else if (child is HtmlElement c && !IsFurniture(c.Name))
                    {
                        if (c.Name == "tr")
                        {
                            rows.Add(c);
                        }
                        else
                        {
                            Problem(c.Pos, c.Name, "<" + c.Name + "> is not supported in a <" + group.Name + ">, which holds <tr> rows");
                        }
                    }
                }

                return rows;
            }

            /// <summary>The <c>th</c> cells of the header row, which makes no node: the table draws it from the titles.</summary>
            private List<HtmlElement> HeaderCells(HtmlElement tr)
            {
                NoNode(tr, false);
                var cells = new List<HtmlElement>();
                var reported = false;
                foreach (var child in tr.Children)
                {
                    if (child is HtmlText t)
                    {
                        if (!IsBlank(t.Text) && !reported)
                        {
                            reported = true;
                            Problem(t.Pos, "text", "a header row holds <th> cells, not text");
                        }
                    }
                    else if (child is HtmlElement c && !IsFurniture(c.Name))
                    {
                        if (c.Name == "th")
                        {
                            cells.Add(c);
                        }
                        else
                        {
                            Problem(c.Pos, c.Name, "<" + c.Name + "> is not supported in the header row, which holds <th> cells");
                        }
                    }
                }

                return cells;
            }

            /// <summary>Sets <c>columns</c> from the header cells' texts and, when any states a width, <c>columnWidths</c>:
            /// a px width is that column's, a column with none shares what is left (star), as in a browser's
            /// <c>table-layout: fixed</c> table.</summary>
            private void Columns(TNode table, List<HtmlElement> header)
            {
                var titles = new List<string>();
                var widths = new List<string>();
                var anyWidth = false;
                var first = header.Count > 0 ? header[0].Pos : table.Pos;
                Loc widthsPos = first;
                foreach (var th in header)
                {
                    foreach (var a in th.Attributes)
                    {
                        if (a.Name != "class" && a.Name != "style")
                        {
                            Problem(a.Pos, a.Name, "attribute '" + a.Name + "' is not supported on <th>: a header cell is its column's title, not a node");
                        }
                    }

                    foreach (var k in Kids(th))
                    {
                        Problem(k.Pos, k.Name, "<" + k.Name + "> inside <th> is not supported, a header cell holds its column's title as text");
                    }

                    titles.Add(Collapse(string.Concat(th.Children.OfType<HtmlText>().Select(x => x.Text))));
                    var width = "\"star\"";
                    foreach (var kv in th.Style.Where(kv => !kv.Value.Inherited))
                    {
                        if (kv.Key == "box-sizing" || (kv.Value.Universal && kv.Key != "width"))
                        {
                            continue;
                        }

                        if (kv.Key != "width")
                        {
                            Problem(kv.Value.Pos, kv.Key, "property '" + kv.Key + "' has no effect on <th>: the header row's colours, font and padding are the theme's, and a <th> reads only width");
                            continue;
                        }

                        var v = kv.Value.Text.Trim().ToLowerInvariant();
                        if (v == "auto")
                        {
                            continue;
                        }

                        if (v.EndsWith("%", StringComparison.Ordinal))
                        {
                            Problem(kv.Value.ValuePos, "width", "a column's width is a px length, or none to share what is left; a percentage is not read");
                        }
                        else if (Len(kv.Value, out var px))
                        {
                            width = Num(px);
                            if (!anyWidth)
                            {
                                widthsPos = kv.Value.Pos;
                            }

                            anyWidth = true;
                        }
                    }

                    foreach (var kv in th.HoverStyle)
                    {
                        if (kv.Value.Universal)
                        {
                            continue;
                        }

                        Problem(kv.Value.Pos, kv.Key, "property '" + kv.Key + "' under :hover has no effect on <th>, the header row is the theme's");
                    }

                    widths.Add(width);
                }

                table.Set("columns", StrList(titles), first);
                if (anyWidth)
                {
                    table.Set("columnWidths", "[" + string.Join(",", widths) + "]", widthsPos);
                }
            }

            /// <summary>A row of <c>td</c> cells: a <c>tableRow</c> whose children are the cells in column order.</summary>
            private TNode? BodyRow(HtmlElement tr, int columns)
            {
                CheckAttrs(tr);
                TableLayout(tr);
                foreach (var name in new[] { "width", "padding" })
                {
                    if (tr.Style.TryGetValue(name, out var sv) && !sv.Inherited && !sv.Universal)
                    {
                        Problem(sv.Pos, name, "property '" + name + "' has no effect on <tr>, as in CSS; size or pad its cells");
                    }
                }

                if (tr.Style.TryGetValue("width", out var uw) && !uw.Inherited && uw.Universal)
                {
                    // CSS ignores a row's width, so a reset's width lands nowhere: drop it rather than emit it on the tableRow.
                    tr.Style.Remove("width");
                }

                var rn = new TNode("tableRow", tr.Pos);
                var cells = 0;
                var reported = false;
                foreach (var child in tr.Children)
                {
                    if (child is HtmlText t)
                    {
                        if (!IsBlank(t.Text) && !reported)
                        {
                            reported = true;
                            Problem(t.Pos, "text", "a row holds <td> cells, not text");
                        }

                        continue;
                    }

                    var c = (HtmlElement)child;
                    if (IsFurniture(c.Name))
                    {
                        continue;
                    }

                    if (c.Name == "th")
                    {
                        Problem(c.Pos, "th", "a <th> belongs in the header row; a row holds <td> cells");
                        continue;
                    }

                    if (c.Name != "td")
                    {
                        Problem(c.Pos, c.Name, "<" + c.Name + "> is not supported in a row, which holds <td> cells");
                        continue;
                    }

                    cells++;
                    if (columns >= 0 && cells == columns + 1)
                    {
                        Problem(c.Pos, "td", "this row has more cells than the table has columns (" + columns.ToString(CultureInfo.InvariantCulture) + "); a cell past the last column is not drawn");
                    }

                    var cn = Cell(c);
                    if (cn != null)
                    {
                        rn.Children.Add(cn);
                    }
                }

                Finish(rn, tr, null, true, TextMode.Inherit, true);
                return rn;
            }

            /// <summary>A cell: read as a <c>div</c> in block flow (text, or elements stacked as a div stacks them). It takes no
            /// display of its own: a browser takes a cell with one out of the table's columns.</summary>
            private TNode? Cell(HtmlElement td)
            {
                if (td.Style.TryGetValue("display", out var d) && !d.Inherited && !d.Universal)
                {
                    Problem(d.ValuePos, "display", "a <td> takes no display; put a <div style=\"display:flex\"> inside it to lay its content out in a row");
                    return null;
                }

                var sized = false;
                foreach (var name in new[] { "width", "height" })
                {
                    if (td.Style.TryGetValue(name, out var sv) && !sv.Inherited && sv.Universal)
                    {
                        // A reset's size means nothing to a cell (it is as wide as its column): drop it so it lands nowhere.
                        td.Style.Remove(name);
                    }
                    else if (td.Style.TryGetValue(name, out sv) && !sv.Inherited)
                    {
                        sized = true;
                        Problem(sv.Pos, name, name == "width"
                            ? "a cell is as wide as its column; set the column's width on its <th>"
                            : "a cell is as high as its row; set the row's height on its <tr>");
                    }
                }

                return sized ? null : Container(td, null, false);
            }

            /// <summary>A layout property on a table, a row group or a row is a problem: the table lays out its own rows and columns.</summary>
            private void TableLayout(HtmlElement el)
            {
                foreach (var name in TableLayoutNames)
                {
                    if (el.Style.TryGetValue(name, out var sv) && !sv.Inherited && !sv.Universal)
                    {
                        Problem(sv.Pos, name, "property '" + name + "' has no effect on <" + el.Name + ">: a table lays out its own rows and columns");
                    }
                }
            }

            /// <summary>An element that makes no node of its own (a <c>thead</c>, a <c>tbody</c>, the header row) takes only
            /// <c>class</c> and <c>style</c>, and a property declared on it has nothing to land on, except the text properties a
            /// <c>tbody</c> passes down to its cells.</summary>
            private void NoNode(HtmlElement el, bool passesText)
            {
                foreach (var a in el.Attributes)
                {
                    if (a.Name != "class" && a.Name != "style")
                    {
                        Problem(a.Pos, a.Name, "attribute '" + a.Name + "' is not supported on <" + el.Name + ">, which makes no node of its own");
                    }
                }

                TableLayout(el);
                foreach (var kv in el.Style)
                {
                    // box-sizing is not inherited, so the usual `* { box-sizing: border-box }` reset lands on these directly.
                    if (!kv.Value.Inherited && !kv.Value.Universal && kv.Key != "box-sizing" && Array.IndexOf(TableLayoutNames, kv.Key) < 0 && !(passesText && CssProperties.IsInherited(kv.Key)))
                    {
                        Problem(kv.Value.Pos, kv.Key, "property '" + kv.Key + "' has no effect on <" + el.Name + ">, which makes no node of its own"
                            + (passesText ? "" : "; the header row's look is the theme's"));
                    }
                }

                foreach (var kv in el.HoverStyle)
                {
                    if (kv.Value.Universal)
                    {
                        continue;
                    }

                    Problem(kv.Value.Pos, kv.Key, "property '" + kv.Key + "' under :hover has no effect on <" + el.Name + ">, which makes no node of its own");
                }
            }

            private static string StrList(List<string> items) => "[" + string.Join(",", items.Select(Str)) + "]";

            private void Bind(TNode tn, HtmlAttribute name)
            {
                var v = name.Value;
                // Restates PrototypeTargets.StateName in DIR.Lib (this assembly cannot reference it): Prototype.Load
                // rejects a bind to the read-only 'target' state, so a build-time translation must too.
                // The loader's other bind rules: the name shape (checked below), and that only kinds with a bind take one
                // (textInput, checkbox, dropdown, slider, switch, buttonGroup, segmented and tabs all bind). The id-equals-key rule cannot fail
                // because this translator emits no keys.
                if (v == "target")
                {
                    Problem(name.ValuePos, "name", "'target' is read-only state (the player sets it from the design width); an input cannot bind it");
                }
                else if (v.Length > 0 && !char.IsDigit(v[0]) && v.All(c => c == '_' || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')))
                {
                    tn.Set("bind", Str(v), name.Pos);
                }
                else
                {
                    Problem(name.ValuePos, "name", "name '" + v + "' is not a state name (letters, digits and '_', not starting with a digit)");
                }
            }

            private static string InputType(HtmlElement el)
            {
                var t = el.Attr("type");
                return t == null ? "text" : t.Value.Trim().ToLowerInvariant();
            }

            // ---------- the shared parts of a node ----------

            private enum TextMode { Emit, Inherit, Themed, None, Input, Icon, Fill }

            private void SetText(TNode tn, HtmlElement el)
            {
                var text = Collapse(string.Concat(el.Children.OfType<HtmlText>().Select(t => t.Text)));
                tn.Set("text", Str(text), FirstTextPos(el));
            }

            private static Loc FirstTextPos(HtmlElement el)
            {
                var t = el.Children.OfType<HtmlText>().FirstOrDefault();
                return t != null ? t.Pos : el.Pos;
            }

            private void Finish(TNode tn, HtmlElement el, string? parentAxis, bool container, TextMode mode, bool emitId)
            {
                if (!container)
                {
                    // display and the flex properties are checked here for a leaf; a container did it in Layout.
                    Layout(tn, el, false);
                }

                ApplyCommon(tn, el, parentAxis);
                ApplyGlobals(tn, el);
                Grow(tn, el, parentAxis);
                TextStyle(tn, el, mode);
                if (emitId && el.Id != null)
                {
                    if (IsNodeId(el.Id))
                    {
                        tn.Set("id", Str(el.Id), el.Attr("id")!.Pos);
                    }
                    else
                    {
                        Problem(el.Attr("id")!.ValuePos, "id", "id '" + el.Id + "' may hold only letters, digits, '-' and '_'");
                    }
                }
            }

            /// <summary>Reads display and the flex and grid properties. Returns the axis a flex container lays its children on
            /// ("row" or "column", or "wrap" for a wrapping one), or null for block flow, a grid and any leaf.</summary>
            private string? Layout(TNode tn, HtmlElement el, bool container, bool special = false)
            {
                var flex = false;
                var grid = false;
                if (el.Style.TryGetValue("display", out var d))
                {
                    var v = d.Text.Trim().ToLowerInvariant();
                    if (v == "flex" || v == "grid")
                    {
                        if (special)
                        {
                            Problem(d.ValuePos, "display", "display:" + v + " is not supported on a dock, overlay, modal or radiogroup, which lay out their children themselves");
                        }
                        else if (!container)
                        {
                            Problem(d.ValuePos, "display", "display:" + v + " has no effect on <" + el.Name + ">, which holds text or is a control");
                        }
                        else if (v == "flex")
                        {
                            flex = true;
                        }
                        else
                        {
                            grid = true;
                        }
                    }
                    else if (v != "block")
                    {
                        Problem(d.ValuePos, "display", "display '" + d.Text.Trim() + "' is not block, flex or grid");
                    }
                }

                var useful = container && flex;
                foreach (var name in FlexProps)
                {
                    if (!el.Style.TryGetValue(name, out var sv) || (grid && name == "gap"))
                    {
                        continue;
                    }

                    if (grid)
                    {
                        Problem(sv.Pos, name, "property '" + name + "' is not supported on a grid");
                    }
                    else if (!useful)
                    {
                        Problem(sv.Pos, name, "property '" + name + "' needs display:flex on a container");
                    }
                }

                if (!flex && el.Style.TryGetValue("flex-wrap", out var fwBad))
                {
                    Problem(fwBad.Pos, "flex-wrap", "property 'flex-wrap' needs display:flex on a container");
                }

                if (!grid && el.Style.TryGetValue("grid-template-columns", out var gtcBad))
                {
                    Problem(gtcBad.Pos, "grid-template-columns", "property 'grid-template-columns' needs display:grid on a container");
                }

                if (grid)
                {
                    tn.Kind = "grid";
                    if (!el.Style.TryGetValue("grid-template-columns", out var gtc))
                    {
                        Problem(d!.ValuePos, "display", "a grid needs grid-template-columns, as repeat(N, 1fr)");
                    }
                    else if (GridColumns(gtc.Text, out var cols))
                    {
                        tn.Set("columns", cols.ToString(CultureInfo.InvariantCulture), gtc.Pos);
                    }
                    else
                    {
                        Problem(gtc.ValuePos, "grid-template-columns", "grid-template-columns '" + gtc.Text.Trim() + "' is not N equal columns: use repeat(N, 1fr) or N times 1fr");
                    }

                    if (el.Style.TryGetValue("gap", out var ggap) && Len(ggap, out var gpx))
                    {
                        tn.Set("gap", Num(gpx), ggap.Pos);
                    }

                    return null;
                }

                if (!useful)
                {
                    return null;
                }

                var column = false;
                if (el.Style.TryGetValue("flex-direction", out var dir))
                {
                    var v = dir.Text.Trim().ToLowerInvariant();
                    if (v == "column")
                    {
                        column = true;
                    }
                    else if (v != "row")
                    {
                        Problem(dir.ValuePos, "flex-direction", "flex-direction '" + dir.Text.Trim() + "' is not row or column");
                    }
                }

                var wrap = false;
                if (el.Style.TryGetValue("flex-wrap", out var fw))
                {
                    var v = fw.Text.Trim().ToLowerInvariant();
                    if (v == "wrap")
                    {
                        wrap = true;
                    }
                    else if (v != "nowrap")
                    {
                        Problem(fw.ValuePos, "flex-wrap", "flex-wrap '" + fw.Text.Trim() + "' is not wrap or nowrap");
                    }
                }

                tn.Kind = wrap ? "wrap" : column ? "vstack" : "hstack";
                if (wrap && column)
                {
                    tn.Set("vertical", "true", dir!.Pos);
                }

                if (el.Style.TryGetValue("gap", out var gap) && Len(gap, out var px))
                {
                    tn.Set("gap", Num(px), gap.Pos);
                }

                foreach (var jname in new[] { "justify-content", "align-items" })
                {
                    if (wrap && el.Style.TryGetValue(jname, out var wsv))
                    {
                        Problem(wsv.Pos, jname, "property '" + jname + "' is not supported on a wrapping container (the wrap kind takes neither justify nor align)");
                    }
                }

                if (!wrap && el.Style.TryGetValue("justify-content", out var j))
                {
                    var v = j.Text.Trim().ToLowerInvariant();
                    var m = v == "start" || v == "flex-start" ? "start" : v == "center" ? "center" : v == "end" || v == "flex-end" ? "end" : v == "space-between" ? "spaceBetween" : null;
                    if (m == null)
                    {
                        Problem(j.ValuePos, "justify-content", "justify-content '" + j.Text.Trim() + "' is not start, center, end or space-between");
                    }
                    else
                    {
                        tn.Set("justify", Str(m), j.Pos);
                    }
                }

                if (!wrap && el.Style.TryGetValue("align-items", out var a))
                {
                    var v = a.Text.Trim().ToLowerInvariant();
                    if (v == "stretch")
                    {
                        if (!column)
                        {
                            Problem(a.ValuePos, "align-items", "align-items:stretch is supported on a column only; a row centres its children (use start, center or end)");
                        }

                        return column ? "column" : "row";
                    }

                    var m = v == "start" || v == "flex-start" ? "start" : v == "center" ? "center" : v == "end" || v == "flex-end" ? "end" : null;
                    if (m == null)
                    {
                        Problem(a.ValuePos, "align-items", "align-items '" + a.Text.Trim() + "' is not start, center or end");
                    }
                    else
                    {
                        tn.Set("align", Str(m), a.Pos);
                    }
                }

                return wrap ? "wrap" : column ? "column" : "row";
            }

            /// <summary>Reads N equal tracks: repeat(N, 1fr), or 1fr written N times.</summary>
            private static bool GridColumns(string text, out int n)
            {
                n = 0;
                var t = text.Trim().ToLowerInvariant();
                if (t.StartsWith("repeat(", StringComparison.Ordinal) && t.EndsWith(")", StringComparison.Ordinal))
                {
                    var inner = t.Substring(7, t.Length - 8);
                    var comma = inner.IndexOf(',');
                    if (comma < 0 || inner.Substring(comma + 1).Trim() != "1fr")
                    {
                        return false;
                    }

                    var count = inner.Substring(0, comma).Trim();
                    return count.Length > 0 && count.All(c => c >= '0' && c <= '9') && int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= 1 && n <= 1000;
                }

                var parts = Split(t);
                if (parts.Count == 0 || parts.Any(p => p != "1fr"))
                {
                    return false;
                }

                n = parts.Count;
                return true;
            }

            private string? FormOf(HtmlElement el)
            {
                if (el.Attr("data-dock") != null)
                {
                    return "dock";
                }

                if (el.Style.TryGetValue("position", out var pos) && pos.Text.Trim().ToLowerInvariant() == "relative")
                {
                    return "overlay";
                }

                var kids = Kids(el).Where(c => !_consumed.Contains(c)).ToList();
                if (kids.Count == 2 && kids[1].Name == "dialog")
                {
                    return "modal";
                }

                return null;
            }

            private static List<HtmlElement> Kids(HtmlElement el)
                => el.Children.OfType<HtmlElement>().Where(c => !IsFurniture(c.Name)).ToList();

            /// <summary>A dock, overlay or modal: a container with its own child rules.</summary>
            private TNode? Special(HtmlElement el, string form, string? parentAxis, bool screenRoot)
            {
                var node = new TNode(form, el.Pos);
                Layout(node, el, true, special: true);
                var kids = Kids(el).Where(c => !_consumed.Contains(c)).ToList();
                var reported = false;
                foreach (var t in el.Children.OfType<HtmlText>())
                {
                    if (!IsBlank(t.Text) && !reported)
                    {
                        reported = true;
                        Problem(t.Pos, "text", "text beside element children is not supported (inline formatting beyond runs of text)");
                    }
                }

                switch (form)
                {
                    case "dock":
                        Dock(node, el, kids);
                        break;
                    case "overlay":
                        Overlay(node, el, kids);
                        break;
                    default:
                        Modal(node, el, kids);
                        break;
                }

                Finish(node, el, parentAxis, true, TextMode.Inherit, !screenRoot || el.Name == "body");
                return node;
            }

            private void Dock(TNode node, HtmlElement el, List<HtmlElement> kids)
            {
                var unsided = 0;
                foreach (var c in kids)
                {
                    var cn = Translate(c, null);
                    var side = c.Attr("data-side");
                    if (side == null)
                    {
                        unsided++;
                        if (unsided == 2)
                        {
                            Problem(c.Pos, c.Name, "a dock needs exactly one child without data-side (the fill), this is a second");
                        }
                    }

                    if (cn == null)
                    {
                        continue;
                    }

                    node.Children.Add(cn);
                    if (side == null)
                    {
                        continue;
                    }

                    var sv = side.Value.Trim();
                    if (sv != "left" && sv != "right" && sv != "top" && sv != "bottom")
                    {
                        Problem(side.ValuePos, "data-side", "data-side '" + side.Value + "' is not left, right, top or bottom");
                        continue;
                    }

                    cn.Set("side", Str(sv), side.Pos);
                    var extent = sv == "left" || sv == "right" ? "width" : "height";
                    var prop = cn.Props.FirstOrDefault(p => p.Name == extent);
                    if (prop == null || !double.TryParse(prop.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                    {
                        Problem(prop?.Pos ?? c.Pos, prop != null ? extent : c.Name, "a '" + sv + "' docked child needs a " + extent + " in px, which is its size along the dock");
                        continue;
                    }

                    cn.Props.Remove(prop);
                    cn.Set("size", prop.Raw, prop.Pos);
                }

                if (unsided == 0)
                {
                    var dock = el.Attr("data-dock")!;
                    Problem(dock.Pos, "data-dock", "a dock needs exactly one child without data-side (the fill)");
                }
            }

            private void Overlay(TNode node, HtmlElement el, List<HtmlElement> kids)
            {
                _positionOk.Add(el);
                if (kids.Count != 2)
                {
                    Problem(kids.Count > 2 ? kids[2].Pos : el.Pos, kids.Count > 2 ? kids[2].Name : el.Name,
                        "an overlay (position:relative) takes exactly two element children, the layer and the one over it, found " + kids.Count.ToString(CultureInfo.InvariantCulture));
                }

                for (var i = 0; i < kids.Count; i++)
                {
                    var c = kids[i];
                    if (i == 1)
                    {
                        _positionOk.Add(c);
                        var hasPos = c.Style.TryGetValue("position", out var pv);
                        if (!hasPos)
                        {
                            Problem(c.Pos, c.Name, "the second child of an overlay needs position:absolute and inset:0");
                        }
                        else if (pv.Text.Trim().ToLowerInvariant() != "absolute")
                        {
                            Problem(pv.ValuePos, "position", "the second child of an overlay needs position:absolute and inset:0");
                        }
                        else if (!c.Style.TryGetValue("inset", out var iv))
                        {
                            Problem(pv.Pos, "position", "the second child of an overlay needs inset:0 beside position:absolute");
                        }
                        else if (!IsZero(iv.Text))
                        {
                            Problem(iv.ValuePos, "inset", "inset '" + iv.Text.Trim() + "' is not 0, the over child fills the layer");
                        }
                    }

                    if (i < 2)
                    {
                        var cn = Translate(c, null);
                        if (cn != null)
                        {
                            node.Children.Add(cn);
                        }
                    }
                }
            }

            private static bool IsZero(string text)
            {
                var t = text.Trim().ToLowerInvariant();
                return t == "0" || t == "0px";
            }

            private void Modal(TNode node, HtmlElement el, List<HtmlElement> kids)
            {
                if (kids.Count != 2 || kids[1].Name != "dialog")
                {
                    Problem(el.Pos, el.Name, "a modal takes two element children, the layer and a dialog, found " + kids.Count.ToString(CultureInfo.InvariantCulture));
                    return;
                }

                var layer = Translate(kids[0], null);
                if (layer != null)
                {
                    node.Children.Add(layer);
                }

                var dlg = kids[1];
                var card = Container(dlg, null, false);
                if (card != null)
                {
                    node.Children.Add(card);
                }

                node.Set("open", dlg.Attr("open") != null ? "true" : "false", dlg.Attr("open")?.Pos ?? dlg.Pos);
                var dismiss = dlg.Attr("data-dismiss");
                if (dismiss != null && CheckAction(dismiss))
                {
                    if (el.Attr("data-action") != null)
                    {
                        Problem(dismiss.Pos, "data-dismiss", "'data-action' on the container and 'data-dismiss' both set the action of this modal, use one");
                    }
                    else
                    {
                        node.Set("action", Str(dismiss.Value), dismiss.Pos, "data-dismiss");
                    }
                }
            }

            private void Grow(TNode tn, HtmlElement el, string? parentAxis)
            {
                if (!el.Style.TryGetValue("flex-grow", out var sv))
                {
                    return;
                }

                if (!double.TryParse(sv.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || n < 0 || double.IsInfinity(n) || double.IsNaN(n))
                {
                    Problem(sv.ValuePos, "flex-grow", "flex-grow '" + sv.Text.Trim() + "' is not a number of zero or more");
                    return;
                }

                if (parentAxis == null)
                {
                    Problem(sv.Pos, "flex-grow", "flex-grow needs a parent with display:flex");
                    return;
                }

                if (parentAxis == "wrap")
                {
                    Problem(sv.Pos, "flex-grow", "flex-grow has no effect in a wrapping container (the wrap kind takes no stretch)");
                    return;
                }

                if (n == 0)
                {
                    return;
                }

                var prop = parentAxis == "row" ? "width" : "height";
                if (tn.Has(prop))
                {
                    Problem(sv.Pos, "flex-grow", "flex-grow and " + prop + " both set the " + prop + " along the parent's axis");
                    return;
                }

                tn.Set(prop, Str("star:" + Num(n)), sv.Pos);
            }

            private void ApplyCommon(TNode tn, HtmlElement el, string? parentAxis = null)
            {
                var s = el.Style;
                if (!_positionOk.Contains(el))
                {
                    foreach (var pname in new[] { "position", "inset" })
                    {
                        if (s.TryGetValue(pname, out var psv))
                        {
                            Problem(psv.Pos, pname, "'" + pname + "' is only supported as position:relative on an overlay and position:absolute with inset:0 on its second child");
                        }
                    }
                }

                // A browser's own stylesheet makes a button, select, progress, checkbox and radio border-box, so a set width on
                // one is its drawn width; a text input and a range stay content-box (checked in headless Edge).
                var borderBox = el.Name == "button" || el.Name == "select" || el.Name == "progress"
                    || (el.Name == "input" && InputType(el) is "checkbox" or "radio");
                if (s.TryGetValue("box-sizing", out var bsz))
                {
                    var bszv = bsz.Text.Trim().ToLowerInvariant();
                    if (bszv == "border-box")
                    {
                        borderBox = true;
                    }
                    else if (bszv == "content-box")
                    {
                        borderBox = false;
                    }
                    else
                    {
                        Problem(bsz.ValuePos, "box-sizing", "box-sizing '" + bsz.Text.Trim() + "' is not content-box or border-box");
                    }
                }

                var lengthDims = new List<string>();
                foreach (var dim in new[] { "width", "height" })
                {
                    if (s.TryGetValue(dim, out var sv))
                    {
                        if (sv.Text.Trim().ToLowerInvariant() == "auto")
                        {
                            tn.Set(dim, "\"auto\"", sv.Pos);
                        }
                        else if (sv.Text.Trim() == "100%")
                        {
                            if (parentAxis == "wrap")
                            {
                                Problem(sv.ValuePos, dim, dim + ":100% has no effect in a wrapping container (the wrap kind takes no stretch)");
                            }
                            else if ((parentAxis == "row" && dim == "width") || (parentAxis == "column" && dim == "height"))
                            {
                                Problem(sv.ValuePos, dim, dim + ":100% along a flex parent's main axis would overflow in a browser, use flex-grow:1");
                            }
                            else
                            {
                                tn.Set(dim, "\"star\"", sv.Pos);
                            }
                        }
                        else if (Len(sv, out var px))
                        {
                            tn.Set(dim, Num(px), sv.Pos);
                            lengthDims.Add(dim);
                        }
                    }
                }

                if (s.TryGetValue("padding", out var pad))
                {
                    Padding(tn, pad);
                }

                if (s.TryGetValue("background", out var bg) && Col(bg, out var c1))
                {
                    tn.Set("background", Str(c1), bg.Pos);
                }

                if (s.TryGetValue("background-color", out var bgc) && Col(bgc, out var c2))
                {
                    tn.Set("background", Str(c2), bgc.Pos);
                }

                Border(tn, s);
                if (!borderBox)
                {
                    // CSS's default box-sizing: a set length is the content box, so padding and the drawn border go outside it.
                    foreach (var dim in lengthDims)
                    {
                        var length = tn.Props.First(p => p.Name == dim);
                        var extra = ContentBoxExtra(tn, dim == "width");
                        if (extra != 0 && double.TryParse(length.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var lv))
                        {
                            tn.Set(dim, Num(lv + extra), length.Pos);
                        }
                    }
                }

                if (s.TryGetValue("border-radius", out var br))
                {
                    var parts = Split(br.Text);
                    if (parts.Count == 1)
                    {
                        if (Len(br, out var px))
                        {
                            tn.Set("borderRadius", Num(px), br.Pos);
                        }
                    }
                    else
                    {
                        Problem(br.ValuePos, "border-radius", "border-radius takes one length");
                    }
                }

                foreach (var kv in el.HoverStyle)
                {
                    if (kv.Key == "background-color")
                    {
                        if (Col(kv.Value, out var hc))
                        {
                            tn.Set("hoverBackground", Str(hc), kv.Value.Pos);
                        }
                    }
                    else
                    {
                        Problem(kv.Value.Pos, kv.Key, "property '" + kv.Key + "' under :hover is not supported, only background-color");
                    }
                }
            }

            /// <summary>Reads the attributes every element takes: the actions (mirroring the loader's ReadAction), the
            /// state conditions (ReadWhen) and the tooltip.</summary>
            private void ApplyGlobals(TNode tn, HtmlElement el)
            {
                var da = el.Attr("data-action");
                var href = el.Attr("href");
                var onclick = el.Attr("onclick");
                var setters = new[] { da, href, onclick }.Where(a => a != null).Select(a => a!)
                    .OrderBy(a => a.Pos.Line).ThenBy(a => a.Pos.Column).ToList();
                if (setters.Count > 1)
                {
                    var second = setters[1];
                    Problem(second.Pos, second.Name, "'" + setters[0].Name + "' and '" + second.Name + "' both set the action of this element, use one");
                }

                if (da != null && CheckAction(da))
                {
                    tn.Set("action", Str(da.Value), da.Pos, "data-action");
                }

                var dd = el.Attr("data-double-action");
                if (dd != null && CheckAction(dd))
                {
                    tn.Set("doubleAction", Str(dd.Value), dd.Pos, "data-double-action");
                }

                var when = el.Attr("data-when");
                if (when != null && CheckWhen(when))
                {
                    tn.Set("when", Str(when.Value), when.Pos);
                }

                var sel = el.Attr("data-selected-when");
                if (sel != null && CheckWhen(sel))
                {
                    tn.Set("selectedWhen", Str(sel.Value), sel.Pos);
                }

                var title = el.Attr("title");
                if (title != null)
                {
                    tn.Set("tooltip", Str(title.Value), title.Pos);
                }
            }

            private static bool IsStateName(string s)
            {
                if (s.Length == 0 || (s[0] >= '0' && s[0] <= '9'))
                {
                    return false;
                }

                foreach (var c in s)
                {
                    if (!(c == '_' || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')))
                    {
                        return false;
                    }
                }

                return true;
            }

            /// <summary>Restates Prototype.Load's ReadAction (this assembly cannot reference DIR.Lib).</summary>
            private bool CheckAction(HtmlAttribute a)
            {
                var v = a.Value;
                var name = a.Name;
                if (v.StartsWith("goto:", StringComparison.Ordinal))
                {
                    if (v.Length == 5)
                    {
                        Problem(a.ValuePos, name, "goto needs a screen id: goto:<screen>");
                        return false;
                    }

                    return true;
                }

                if (v.StartsWith("set:", StringComparison.Ordinal))
                {
                    var rest = v.Substring(4);
                    var eq = rest.IndexOf('=');
                    if (eq < 0 || !IsStateName(rest.Substring(0, eq)))
                    {
                        Problem(a.ValuePos, name, "set needs a state name and a value: set:<name>=<value>");
                        return false;
                    }

                    if (rest.Substring(0, eq) == "target")
                    {
                        Problem(a.ValuePos, name, "'target' is read-only state (the player sets it from the design width); it cannot be set");
                        return false;
                    }

                    return true;
                }

                if (v.StartsWith("toggle:", StringComparison.Ordinal))
                {
                    var n = v.Substring(7);
                    if (!IsStateName(n))
                    {
                        Problem(a.ValuePos, name, "toggle needs a state name: toggle:<name>");
                        return false;
                    }

                    if (n == "target")
                    {
                        Problem(a.ValuePos, name, "'target' is read-only state (the player sets it from the design width); it cannot be toggled");
                        return false;
                    }

                    return true;
                }

                if (v.StartsWith("call:", StringComparison.Ordinal))
                {
                    if (!IsNodeId(v.Substring(5)))
                    {
                        Problem(a.ValuePos, name, "call needs a name of letters, digits, '-' and '_': call:<name>");
                        return false;
                    }

                    return true;
                }

                Problem(a.ValuePos, name, "unknown action '" + v + "': use goto:<screen>, set:<name>=<value>, toggle:<name> or call:<name>");
                return false;
            }

            /// <summary>Restates Prototype.Load's ReadWhen.</summary>
            private bool CheckWhen(HtmlAttribute a)
            {
                var v = a.Value;
                var eq = v.IndexOf('=');
                if (eq < 0 || !IsStateName(v.Substring(0, eq)))
                {
                    Problem(a.ValuePos, a.Name, a.Name + " is a state equality: <name>=<value>");
                    return false;
                }

                if (v.Substring(0, eq) == "target")
                {
                    var value = v.Substring(eq + 1);
                    if (value != "compact" && value != "regular")
                    {
                        Problem(a.ValuePos, a.Name, "'target' is compact or regular, not '" + value + "'");
                        return false;
                    }
                }

                return true;
            }

            private void Padding(TNode tn, StyleValue sv)
            {
                var parts = Split(sv.Text);
                var values = new List<double>();
                foreach (var p in parts)
                {
                    if (!Len(new StyleValue(p, sv.Pos, sv.ValuePos, false), out var px))
                    {
                        return;
                    }

                    values.Add(px);
                }

                double vertical, horizontal;
                if (values.Count == 1)
                {
                    vertical = horizontal = values[0];
                }
                else if (values.Count == 2)
                {
                    vertical = values[0];
                    horizontal = values[1];
                }
                else if (values.Count == 3 && values[0] == values[2])
                {
                    vertical = values[0];
                    horizontal = values[1];
                }
                else if (values.Count == 4 && values[0] == values[2] && values[1] == values[3])
                {
                    vertical = values[0];
                    horizontal = values[1];
                }
                else
                {
                    Problem(sv.ValuePos, "padding", parts.Count > 4 ? "padding takes one to four values" : "padding with uneven sides is not supported, only one value or a vertical and a horizontal one");
                    return;
                }

                tn.Set("padding", Num(horizontal), sv.Pos);
                if (vertical != horizontal)
                {
                    tn.Set("paddingY", Num(vertical), sv.Pos);
                }
            }

            /// <summary>The padding on both sides of an axis plus the drawn border on both sides, from what was emitted.</summary>
            private static double ContentBoxExtra(TNode tn, bool horizontal)
            {
                double Read(string name)
                {
                    var prop = tn.Props.FirstOrDefault(p => p.Name == name);
                    return prop != null && double.TryParse(prop.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : -1;
                }

                var pad = Math.Max(Read("padding"), 0);
                var padAxis = pad;
                if (!horizontal)
                {
                    var py = Read("paddingY");
                    padAxis = py >= 0 ? py : pad;
                }

                var border = 0.0;
                if (tn.Has("border"))
                {
                    var bw = Read("borderWidth");
                    border = bw >= 0 ? bw : 1;
                }

                return padAxis * 2 + border * 2;
            }

            private void Border(TNode tn, Dictionary<string, StyleValue> s)
            {
                string? colour = null;
                string? width = null;
                var none = false;
                Loc colourPos = default, widthPos = default;
                if (s.TryGetValue("border", out var b))
                {
                    var parts = Split(b.Text);
                    var hasLen = false;
                    var hasColour = false;
                    var hasStyle = false;
                    foreach (var part in parts)
                    {
                        var lower = part.ToLowerInvariant();
                        if (lower == "solid" || lower == "none")
                        {
                            hasStyle = true;
                            none = lower == "none";
                        }
                        else if (lower == "dashed" || lower == "dotted" || lower == "double" || lower == "groove" || lower == "ridge" || lower == "inset" || lower == "outset" || lower == "hidden")
                        {
                            Problem(b.ValuePos, "border", "border style '" + part + "' is not solid or none");
                            return;
                        }
                        else if (lower.Length > 0 && (char.IsDigit(lower[0]) || lower[0] == '.'))
                        {
                            if (hasLen)
                            {
                                Problem(b.ValuePos, "border", "border takes one width, one style and one colour");
                                return;
                            }

                            hasLen = true;
                            if (!Len(new StyleValue(part, b.Pos, b.ValuePos, false), out var px))
                            {
                                return;
                            }

                            width = Num(px);
                            widthPos = b.Pos;
                        }
                        else
                        {
                            if (hasColour)
                            {
                                Problem(b.ValuePos, "border", "border takes one width, one style and one colour");
                                return;
                            }

                            hasColour = true;
                            if (!Col(new StyleValue(part, b.Pos, b.ValuePos, false), out var c))
                            {
                                return;
                            }

                            colour = c;
                            colourPos = b.Pos;
                        }
                    }

                    if (!none && (!hasLen || !hasStyle || !hasColour))
                    {
                        Problem(b.ValuePos, "border", "border needs a width, 'solid' and a colour, as in '1px solid #888'");
                        return;
                    }
                }

                if (s.TryGetValue("border-width", out var bw))
                {
                    if (Split(bw.Text).Count != 1)
                    {
                        Problem(bw.ValuePos, "border-width", "border-width takes one length");
                        return;
                    }

                    if (Len(bw, out var px))
                    {
                        width = Num(px);
                        widthPos = bw.Pos;
                    }
                }

                if (s.TryGetValue("border-style", out var bs))
                {
                    var v = bs.Text.Trim().ToLowerInvariant();
                    if (v == "none")
                    {
                        none = true;
                    }
                    else if (v == "solid")
                    {
                        none = false;
                    }
                    else
                    {
                        Problem(bs.ValuePos, "border-style", "border style '" + bs.Text.Trim() + "' is not solid or none (one value)");
                        return;
                    }
                }

                if (s.TryGetValue("border-color", out var bc))
                {
                    if (Split(bc.Text).Count != 1 && !bc.Text.Trim().StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
                    {
                        Problem(bc.ValuePos, "border-color", "border-color takes one colour (per-side colours are not supported)");
                        return;
                    }

                    if (Col(bc, out var c))
                    {
                        colour = c;
                        colourPos = bc.Pos;
                    }
                }

                if (none)
                {
                    return;
                }

                if (colour != null)
                {
                    tn.Set("border", Str(colour), colourPos);
                }

                if (width != null)
                {
                    tn.Set("borderWidth", width, widthPos);
                }
            }

            private void TextStyle(TNode tn, HtmlElement el, TextMode mode)
            {
                foreach (var name in TextProps)
                {
                    if (!el.Style.TryGetValue(name, out var sv))
                    {
                        continue;
                    }

                    if (mode == TextMode.Fill)
                    {
                        // A slider or progress takes color as its fill; the font properties mean nothing to it.
                        if (!sv.Inherited)
                        {
                            if (name == "color")
                            {
                                if (Col(sv, out var fc))
                                {
                                    tn.Set("color", Str(fc), sv.Pos);
                                }
                            }
                            else if (!sv.Universal)
                            {
                                Problem(sv.Pos, name, "property '" + name + "' has no effect on <" + el.Name + ">");
                            }
                        }

                        continue;
                    }

                    if (mode == TextMode.Icon)
                    {
                        if (name == "color")
                        {
                            if (Col(sv, out var ic))
                            {
                                tn.Set("color", Str(ic), sv.Pos);
                            }
                        }
                        else if (name == "font-size")
                        {
                            if (Len(sv, out var ipx))
                            {
                                tn.Set("iconSize", Num(ipx), sv.Pos);
                            }
                        }
                        else if (!sv.Inherited && !sv.Universal)
                        {
                            Problem(sv.Pos, name, "property '" + name + "' has no effect on <" + el.Name + ">");
                        }

                        continue;
                    }

                    if (sv.Inherited)
                    {
                        var heading = el.Name == "h1" || el.Name == "h2" || el.Name == "h3";
                        if (mode != TextMode.Emit || (heading && (name == "font-size" || name == "font-weight")))
                        {
                            continue;
                        }
                    }
                    else if (sv.Universal && (mode == TextMode.Themed || mode == TextMode.None || (mode == TextMode.Input && name != "font-size")))
                    {
                        // A reset (`* { color: ... }`) reaches every element; the control ignores it rather than reporting it.
                        continue;
                    }
                    else if (mode == TextMode.Themed)
                    {
                        Problem(sv.Pos, name, "property '" + name + "' on <" + el.Name + "> is not supported, the themed control draws its own text");
                        continue;
                    }
                    else if (mode == TextMode.None || (mode == TextMode.Input && name != "font-size"))
                    {
                        Problem(sv.Pos, name, "property '" + name + "' has no effect on <" + el.Name + ">");
                        continue;
                    }

                    var emit = mode == TextMode.Emit || mode == TextMode.Input;
                    switch (name)
                    {
                        case "color":
                            if (Col(sv, out var c) && emit)
                            {
                                tn.Set("color", Str(c), sv.Pos);
                            }

                            break;
                        case "font-size":
                            if (Len(sv, out var px) && emit)
                            {
                                tn.Set("fontSize", Num(px), sv.Pos);
                            }

                            break;
                        case "font-weight":
                            var w = sv.Text.Trim().ToLowerInvariant();
                            if (w == "bold" || w == "700")
                            {
                                if (emit)
                                {
                                    tn.Set("weight", "\"bold\"", sv.Pos);
                                }
                            }
                            else if (w == "normal" || w == "400")
                            {
                                if (emit)
                                {
                                    tn.Set("weight", "\"regular\"", sv.Pos);
                                }
                            }
                            else
                            {
                                Problem(sv.ValuePos, "font-weight", "font-weight '" + sv.Text.Trim() + "' is not bold, 700, normal or 400");
                            }

                            break;
                        case "font-family":
                            if (sv.Text.Trim().ToLowerInvariant() == "monospace")
                            {
                                if (emit)
                                {
                                    tn.Set("face", "\"mono\"", sv.Pos);
                                }
                            }
                            else
                            {
                                Problem(sv.ValuePos, "font-family", "font-family '" + sv.Text.Trim() + "' is not monospace");
                            }

                            break;
                        case "text-align":
                            var al = sv.Text.Trim().ToLowerInvariant();
                            var m = al == "left" || al == "start" ? "near" : al == "center" ? "center" : al == "right" || al == "end" ? "far" : null;
                            if (m == null)
                            {
                                Problem(sv.ValuePos, "text-align", "text-align '" + sv.Text.Trim() + "' is not left, center or right");
                            }
                            else if (emit)
                            {
                                tn.Set("align", Str(m), sv.Pos);
                            }

                            break;
                    }
                }
            }

            // ---------- readers and small helpers ----------

            private bool Len(StyleValue sv, out double px)
            {
                var tmp = new List<HtmlProblem>();
                var ok = CssValues.TryReadLength(sv.Text, sv.ValuePos, tmp, out px);
                foreach (var p in tmp)
                {
                    AddProblem(p);
                }

                return ok;
            }

            private bool Col(StyleValue sv, out string colour)
            {
                var tmp = new List<HtmlProblem>();
                var ok = CssValues.TryReadColor(sv.Text, sv.ValuePos, tmp, out colour);
                foreach (var p in tmp)
                {
                    AddProblem(p);
                }

                return ok;
            }

            /// <summary>Splits on white space outside parentheses.</summary>
            private static List<string> Split(string text)
            {
                var parts = new List<string>();
                var depth = 0;
                var sb = new StringBuilder();
                foreach (var ch in text.Trim())
                {
                    if (ch == '(')
                    {
                        depth++;
                    }
                    else if (ch == ')')
                    {
                        depth--;
                    }

                    if (depth == 0 && char.IsWhiteSpace(ch))
                    {
                        if (sb.Length > 0)
                        {
                            parts.Add(sb.ToString());
                            sb.Clear();
                        }
                    }
                    else
                    {
                        sb.Append(ch);
                    }
                }

                if (sb.Length > 0)
                {
                    parts.Add(sb.ToString());
                }

                return parts;
            }

            private void CheckAttrs(HtmlElement el, string[]? allowed = null, bool screenRootId = false)
            {
                foreach (var a in el.Attributes)
                {
                    if (a.Name == "id" || a.Name == "class" || a.Name == "style" || Array.IndexOf(GlobalAttributes, a.Name) >= 0 || (allowed != null && Array.IndexOf(allowed, a.Name) >= 0))
                    {
                        continue;
                    }

                    Problem(a.Pos, a.Name, "attribute '" + a.Name + "' is not supported on <" + el.Name + ">");
                }
            }

            private static bool HasValue(HtmlAttribute a) => a.HasValue && a.Value.Length > 0;

            private static bool IsNodeId(string v)
            {
                if (v.Length == 0)
                {
                    return false;
                }

                foreach (var c in v)
                {
                    if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_'))
                    {
                        return false;
                    }
                }

                return true;
            }

            private static bool IsBlank(string s)
            {
                foreach (var c in s)
                {
                    if (!(c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\f'))
                    {
                        return false;
                    }
                }

                return true;
            }

            private static string Collapse(string s)
            {
                var sb = new StringBuilder();
                var space = false;
                foreach (var c in s)
                {
                    if (c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\f')
                    {
                        space = sb.Length > 0;
                    }
                    else
                    {
                        if (space)
                        {
                            sb.Append(' ');
                            space = false;
                        }

                        sb.Append(c);
                    }
                }

                return sb.ToString();
            }

            private void Problem(Loc pos, string subject, string message) => AddProblem(pos.Problem(subject, message));

            private void AddProblem(HtmlProblem p)
            {
                if (_seen.Add((p.File ?? "") + "|" + p.Line + "|" + p.Column + "|" + p.Message))
                {
                    _problems.Add(p);
                }
            }

            // ---------- JSON ----------

            private static void WriteNode(StringBuilder sb, TNode n, string path, Dictionary<string, Loc> map)
            {
                map[path] = n.Pos;
                map[path + ".kind"] = n.Pos;
                sb.Append("{\"kind\":").Append(Str(n.Kind));
                foreach (var p in n.Props)
                {
                    sb.Append(',').Append(Str(p.Name)).Append(':').Append(p.Raw);
                    map[path + "." + p.Name] = p.Pos;
                }

                if (n.Children.Count > 0)
                {
                    sb.Append(",\"children\":[");
                    map[path + ".children"] = n.Pos;
                    for (var i = 0; i < n.Children.Count; i++)
                    {
                        if (i > 0)
                        {
                            sb.Append(',');
                        }

                        WriteNode(sb, n.Children[i], path + ".children[" + i.ToString(CultureInfo.InvariantCulture) + "]", map);
                    }

                    sb.Append(']');
                }

                sb.Append('}');
            }

            private static string Num(double d) => d.ToString("R", CultureInfo.InvariantCulture);

            private static string Str(string s)
            {
                var sb = new StringBuilder("\"");
                foreach (var c in s)
                {
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < 0x20)
                            {
                                sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                sb.Append(c);
                            }

                            break;
                    }
                }

                return sb.Append('"').ToString();
            }
        }
    }
}
