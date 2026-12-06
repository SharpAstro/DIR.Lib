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
}
