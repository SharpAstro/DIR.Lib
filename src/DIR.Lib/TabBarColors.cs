namespace DIR.Lib;

/// <summary>
/// Colour palette for <see cref="TabBar{TSurface}"/>. Defaults are the values the bar has always drawn, so a
/// consumer that sets nothing looks exactly as before.
/// </summary>
/// <remarks>
/// Split the way a themeable palette has to be: the surfaces and the text carry the theme, the accent
/// does not. <see cref="ActiveAccent"/> says "this is the tab you are on", and that meaning is the same
/// on a light strip as on a dark one — running it through a theme changes what it communicates rather
/// than how it reads. A consumer wanting a light bar overrides the six surface and text colours and
/// leaves the accent alone.
/// </remarks>
public record TabBarColors
{
    /// <summary>Fill behind the whole strip, including past the last tab. Default: near-black (#14141c).</summary>
    public RGBAColor32 BarBackground { get; init; } = new(0x14, 0x14, 0x1c, 0xff);

    /// <summary>Fill of the active tab. Default: lifted slate (#2c2c3c).</summary>
    public RGBAColor32 ActiveBackground { get; init; } = new(0x2c, 0x2c, 0x3c, 0xff);

    /// <summary>Fill of every other tab. Default: recessed slate (#1c1c26).</summary>
    public RGBAColor32 InactiveBackground { get; init; } = new(0x1c, 0x1c, 0x26, 0xff);

    /// <summary>
    /// Fill of an idle tab under the pointer. <b>Null (the default) means it takes
    /// <see cref="ActiveBackground"/></b>, which is what the strip has always drawn.
    /// </summary>
    /// <remarks>
    /// Defaulting to the active plate is deliberate and stays the default: a hovered tab previews what
    /// clicking gives you, it is what the + already does, and a palette that names only two chrome
    /// surfaces has no third tone to offer — inventing one by blending would paint a colour the theme
    /// never chose.
    /// <para>
    /// It is nullable rather than absent because that reasoning stops holding for a strip whose theme
    /// DOES name a third surface, and for one drawing no accent. Hover and active are then rendered
    /// identically, so the strip cannot say which tab a click would actually take you to — and a nav
    /// rail is exactly that case, since its selected cell is a filled plate rather than a plate plus an
    /// accent. Set this and the three states are three tones again.
    /// </para>
    /// </remarks>
    public RGBAColor32? HoverBackground { get; init; }

    /// <summary>Rule between tabs and along the bar's bottom edge. Default: mid slate (#3a3a48).</summary>
    public RGBAColor32 Separator { get; init; } = new(0x3a, 0x3a, 0x48, 0xff);

    /// <summary>Strip marking the active tab. Default: blue (#4488ff). Semantic, not decorative — see
    /// the remarks on <see cref="TabBarColors"/> before theming it.</summary>
    public RGBAColor32 ActiveAccent { get; init; } = new(0x44, 0x88, 0xff, 0xff);

    /// <summary>Label of the active tab. Default: near-white (#f0f0f0).</summary>
    public RGBAColor32 ActiveText { get; init; } = new(0xf0, 0xf0, 0xf0, 0xff);

    /// <summary>Label of every other tab, dimmed so the active one reads first. Default: grey (#9a9aa6).</summary>
    public RGBAColor32 InactiveText { get; init; } = new(0x9a, 0x9a, 0xa6, 0xff);

    /// <summary>The per-tab close mark. Default: light grey (#c0c0c8).</summary>
    public RGBAColor32 CloseMark { get; init; } = new(0xc0, 0xc0, 0xc8, 0xff);

    /// <summary>
    /// Label of a tab that cannot be selected (<see cref="TabItem{T}.IsEnabled"/> false). Default: dark
    /// slate (#4a4a58) — the SEPARATOR weight rather than a third text tone, deliberately.
    /// </summary>
    /// <remarks>
    /// A disabled tab is not de-emphasised text, it is an affordance that is not there, and WCAG exempts
    /// inactive components from the contrast minimums for exactly that reason. Taking a text role instead
    /// makes it read as merely quiet — indistinguishable from an idle tab, so the strip stops saying which
    /// of its tabs will answer a click.
    /// </remarks>
    public RGBAColor32 DisabledText { get; init; } = new(0x4a, 0x4a, 0x58, 0xff);

    /// <summary>Base colour of <see cref="TabTint.New"/>. Null (the default) takes <see cref="ActiveAccent"/>.</summary>
    public RGBAColor32? NewTint { get; init; }

    /// <summary>Base colour of <see cref="TabTint.NeedsYou"/>. Null (the default) is amber (#e0a030).</summary>
    public RGBAColor32? NeedsYouTint { get; init; }

    /// <summary>
    /// The colour a <paramref name="tint"/> mark and badge pill are drawn in on <paramref name="plate"/>: the base colour,
    /// moved toward white on a dark plate and toward black on a light one in steps of a tenth until it reaches 3:1 on it.
    /// </summary>
    public RGBAColor32 TintMark(TabTint tint, RGBAColor32 plate)
    {
        var baseColor = tint == TabTint.NeedsYou ? NeedsYouTint ?? new RGBAColor32(0xe0, 0xa0, 0x30, 0xff) : NewTint ?? ActiveAccent;
        var target = plate.RelativeLuminance < 0.18f ? new RGBAColor32(0xff, 0xff, 0xff, 0xff) : new RGBAColor32(0, 0, 0, 0xff);
        var c = baseColor;
        for (var step = 1; step <= 10 && RGBAColor32.ContrastRatio(c, plate) < 3f; step++)
        {
            var t = step / 10f;
            c = new RGBAColor32(
                (byte)(baseColor.Red + (target.Red - baseColor.Red) * t),
                (byte)(baseColor.Green + (target.Green - baseColor.Green) * t),
                (byte)(baseColor.Blue + (target.Blue - baseColor.Blue) * t), 0xff);
        }

        return c;
    }

    /// <summary>The digits' ink on a badge pill of <paramref name="fill"/>: black or white, whichever contrasts more (at least 4.5:1 for any fill).</summary>
    public static RGBAColor32 BadgeInk(RGBAColor32 fill)
    {
        var white = new RGBAColor32(0xff, 0xff, 0xff, 0xff);
        var black = new RGBAColor32(0, 0, 0, 0xff);
        return RGBAColor32.ContrastRatio(white, fill) >= RGBAColor32.ContrastRatio(black, fill) ? white : black;
    }

    /// <summary>
    /// Derives a bar palette from the shared chrome roles in <paramref name="palette"/>, so an app that
    /// already holds a <see cref="UiTheme"/> drives the bar from that one source instead of restating
    /// eight colours next to it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="UiPalette"/> names two chrome surfaces, and the bar draws three: strip, idle tab and
    /// active tab. The strip and idle tabs therefore share <see cref="UiPalette.PanelBg"/> and are told
    /// apart by the separator the bar already rules between them, while the active tab takes
    /// <see cref="UiPalette.HeaderBg"/> — it is the header of the content beneath it, which is what that
    /// role means. Inventing a third tone by blending the two was the alternative and it would put a
    /// colour on screen that the app's theme never chose.
    /// </para>
    /// <para>
    /// <see cref="ActiveAccent"/> is deliberately NOT taken from the palette; it keeps its default for
    /// the reason given on <see cref="TabBarColors"/>. Anything here can still be overridden after the
    /// fact — <c>FromPalette(p) with { InactiveBackground = … }</c> — which is why this is a record.
    /// </para>
    /// </remarks>
    public static TabBarColors FromPalette(UiPalette palette) => new()
    {
        BarBackground = palette.PanelBg,
        InactiveBackground = palette.PanelBg,
        ActiveBackground = palette.HeaderBg,
        Separator = palette.Separator,
        ActiveText = palette.HeaderText,
        InactiveText = palette.DimText,
        CloseMark = palette.BodyText,
        DisabledText = palette.SeparatorStrong,
        // The same roles the notifications edge handle takes, so the two bells agree (and night stays one hue).
        NewTint = palette.Accent,
        NeedsYouTint = palette.Warn,
    };
}
