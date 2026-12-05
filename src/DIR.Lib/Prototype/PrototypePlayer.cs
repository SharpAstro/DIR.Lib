using System;
using System.Linq;
using DIR.Lib.Layout;

namespace DIR.Lib.Prototyping;

/// <summary>
/// Plays a loaded <see cref="PrototypeDocument"/> as an ordinary widget: it holds the current screen and the
/// <see cref="State"/>, builds the screen's tree every frame (<see cref="PrototypeTreeBuilder"/>) and paints it
/// through the usual layout path, so its clicks are <see cref="ClickableRegion"/>s that
/// <see cref="InputRouter"/> reaches like any widget's. A host adds no dispatcher: it paints the player, lists it
/// among the router's widgets and forwards input.
/// </summary>
/// <remarks>
/// The document's design size is scaled to the surface uniformly (the smaller of the two ratios, as a
/// <see cref="DesignScale"/>) and centred, so the prototype keeps its proportions on any surface.
/// </remarks>
public sealed class PrototypePlayer<TSurface> : PixelWidgetBase<TSurface>
{
    private readonly PrototypeTreeBuilder _builder;
    private PrototypeScreen _screen;
    private PrototypeTarget? _target;
    private bool _entryPending = true;

    /// <summary>Creates a player on the document's entry screen.</summary>
    public PrototypePlayer(Renderer<TSurface> renderer, PrototypeDocument document, UiTheme theme, string fontPath)
        : this(renderer, document, theme, new PrototypeFaces { Regular = fontPath })
    {
    }

    /// <summary>
    /// Creates a player on the document's entry screen that draws with <paramref name="faces"/>: a bold run and a
    /// monospace run take their own faces, so a heading, a label and a command line differ from body text.
    /// With only a font path (the other constructor) every run draws in that one face.
    /// </summary>
    public PrototypePlayer(Renderer<TSurface> renderer, PrototypeDocument document, UiTheme theme, PrototypeFaces faces)
        : this(renderer, document, theme, faces, new PrototypeState())
    {
    }

    /// <summary>
    /// Creates a player that plays over <paramref name="state"/>, which the caller owns: a generated class keeps its
    /// state and several players can share it, each reading and writing the same values.
    /// </summary>
    public PrototypePlayer(Renderer<TSurface> renderer, PrototypeDocument document, UiTheme theme, PrototypeFaces faces, PrototypeState state)
        : base(renderer)
    {
        Document = document;
        Theme = theme;
        Faces = faces;
        FontPath = faces.Regular;
        faces.ApplyTo(Ui);
        State = state;
        _builder = new PrototypeTreeBuilder(theme, State, OnAction)
        {
            DesignSize = (document.Width, document.Height),
            MeasureLabel = (text, fontSize) => Renderer.MeasureText(text.AsSpan(), FontPath, fontSize).Width,
        };
        _builder.Called += c => Called?.Invoke(c);
        _screen = Find(document.Entry) ?? document.Screens[0];
    }

    /// <summary>
    /// The folder the <c>image</c> nodes read their pictures from (<see cref="PrototypeAssets"/>); null draws every
    /// image as a placeholder. Set it before the first <see cref="Render"/>: the pictures it reads are kept by path.
    /// </summary>
    public PrototypeAssets? Assets
    {
        get => _builder.Assets;
        set => _builder.Assets = value;
    }

    /// <summary>The faces the prototype draws with.</summary>
    public PrototypeFaces Faces { get; }

    /// <summary>The document being played.</summary>
    public PrototypeDocument Document { get; }

    /// <summary>
    /// The target to draw at; null draws at the document's own width and height. Setting it makes the design size
    /// the target's width and height, so the read-only <c>target</c> state follows it. A target with no size
    /// (<see cref="PrototypeTarget.HasSize"/> false) draws at the document's own width and height.
    /// </summary>
    public PrototypeTarget? Target
    {
        get => _target;
        set
        {
            _target = value;
            _builder.DesignSize = DesignSize;
        }
    }

    /// <summary>The design size in use: the <see cref="Target"/>'s, else the document's.</summary>
    public (float Width, float Height) DesignSize
        => _target is { HasSize: true } t ? (t.Width, t.Height) : (Document.Width, Document.Height);

    /// <summary>The theme the screens are built with.</summary>
    public UiTheme Theme { get; }

    /// <summary>The values screens read and write.</summary>
    public PrototypeState State { get; }

    /// <summary>The screen on show.</summary>
    public PrototypeScreen CurrentScreen => _screen;

    /// <summary>
    /// Raised by a <c>call:</c> action with its name, the node's id and the screen's id. The player stays a pure function
    /// of its document and state: a call only reports, it writes no state and moves to no screen.
    /// </summary>
    public event Action<PrototypeCall>? Called;

    /// <summary>Raised after <see cref="Goto"/> moves to another screen.</summary>
    public event Action<PrototypeScreen>? ScreenChanged;

    /// <summary>The tree builder, for a host that wants the persistent field state.</summary>
    public PrototypeTreeBuilder TreeBuilder => _builder;

    /// <summary>Moves to the screen with this id; false (and no move) when there is none.</summary>
    public bool Goto(string id)
    {
        if (Find(id) is not { } next) return false;
        if (!ReferenceEquals(next, _screen))
        {
            _screen = next;
            _entryPending = true;
            ScreenChanged?.Invoke(next);
        }
        return true;
    }

    /// <summary>Builds the current screen's tree for the current state, without painting.</summary>
    public Node BuildTree()
    {
        // The player owns the design size: TreeBuilder is public, and a size written on it must not leave the
        // target state and the modal centring following one size while Fit scales by another.
        _builder.DesignSize = DesignSize;
        return _builder.Build(_screen);
    }

    /// <summary>The surface rect the design area occupies inside <paramref name="bounds"/>, and its scale.</summary>
    public (RectF32 Rect, DesignScale Scale) Fit(RectF32 bounds)
    {
        var (dw, dh) = DesignSize;
        var s = Math.Min(bounds.Width / dw, bounds.Height / dh);
        if (!(s > 0f)) s = 1f;
        var w = dw * s;
        var h = dh * s;
        return (new RectF32(bounds.X + (bounds.Width - w) / 2f, bounds.Y + (bounds.Height - h) / 2f, w, h), new DesignScale(s));
    }

    /// <summary>Paints the current screen into <paramref name="bounds"/>, one frame.</summary>
    public void Render(RectF32 bounds)
    {
        BeginFrame();
        var (rect, scale) = Fit(bounds);
        // The fitted rect rounded outward to whole pixels: a screen laid out wider than its target paints
        // nothing outside it and answers no press there. Hit areas follow through HitClip.
        var x0 = MathF.Floor(rect.X);
        var y0 = MathF.Floor(rect.Y);
        var x1 = MathF.Ceiling(rect.X + rect.Width);
        var y1 = MathF.Ceiling(rect.Y + rect.Height);
        var clip = new RectF32(x0, y0, x1 - x0, y1 - y0);
        PushClip(clip.X, clip.Y, clip.Width, clip.Height);
        var outer = HitClip;
        HitClip = outer is { } o ? IntersectClip(o, clip) : clip;
        try
        {
            // The animated images read the host's clock, set once per frame; the entry time is the first frame
            // painted after the screen was entered, so a screen always starts its animation at frame 0.
            if (_entryPending)
            {
                _builder.EntryMilliseconds = Ui.MotionMilliseconds;
                _entryPending = false;
            }
            _builder.MotionMilliseconds = Ui.MotionMilliseconds;
            _builder.AnimationPending = false;
            var tree = BuildTree();
            // Only while a frame is still to come: an idle or finished animation asks the host for no more frames.
            if (_builder.AnimationPending) Ui.NoteMoving();
            RenderLayout(tree, rect, FontPath, scale);
        }
        finally
        {
            HitClip = outer;
            PopClip();
        }
    }

    private static RectF32 IntersectClip(RectF32 a, RectF32 b)
    {
        var l = Math.Max(a.X, b.X);
        var t = Math.Max(a.Y, b.Y);
        var r = Math.Min(a.X + a.Width, b.X + b.Width);
        var bt = Math.Min(a.Y + a.Height, b.Y + b.Height);
        return new RectF32(l, t, Math.Max(0f, r - l), Math.Max(0f, bt - t));
    }

    private void OnAction(PrototypeAction action)
    {
        if (action.Kind == PrototypeActionKind.Goto) Goto(action.Target);
    }

    private PrototypeScreen? Find(string id) => Document.Screens.FirstOrDefault(s => s.Id == id);
}
