namespace DIR.Lib.Layout;

/// <summary>
/// The bar a <see cref="Node.Wrap"/> declares behind each of its arranged lines (<see cref="Node.Wrap.LineBar"/>):
/// fill, edge colour, edge width and corner radius, in design units. A pixel surface draws it; a cell surface draws
/// nothing yet. A record with init-only properties, so a field added later is additive.
/// </summary>
public sealed record WrapLineBarStyle
{
    /// <summary>The fill; a fully transparent colour paints no fill.</summary>
    public RGBAColor32 Fill { get; init; }

    /// <summary>The edge colour; a transparent colour or a zero width paints no edge.</summary>
    public RGBAColor32 Edge { get; init; }

    /// <summary>The edge width in design units, drawn inside the bar's rect.</summary>
    public float EdgeWidth { get; init; }

    /// <summary>The corner radius in design units.</summary>
    public float Radius { get; init; }

    /// <summary>The colour of a divider drawn at each join between two neighbouring items on one line, never at a line's start or
    /// end (a horizontal wrap only); a transparent colour or a zero <see cref="DividerWidth"/> draws none.</summary>
    public RGBAColor32 Divider { get; init; }

    /// <summary>The divider width in design units, centred on the join and as tall as the line.</summary>
    public float DividerWidth { get; init; }

    /// <summary>Design units the painter grows the bar by at each END of a line (main axis), outward past the first and last
    /// item, so the bar's round end sits further from the end items than the padding between neighbours. The wrap must
    /// reserve that room itself (a padding of this much on its main axis) so the bar stays inside the room offered. Zero
    /// draws the bar as arranged.</summary>
    public float EndOutset { get; init; }
}
