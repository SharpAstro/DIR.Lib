namespace DIR.Lib.Prototyping;

/// <summary>A <c>call:</c> action reaching the host: what was called, by which node, on which screen.</summary>
public sealed record PrototypeCall
{
    /// <summary>The name after <c>call:</c>.</summary>
    public string Name { get; init; } = "";

    /// <summary>The id of the node whose action ran; null when that node has no id.</summary>
    public string? NodeId { get; init; }

    /// <summary>The id of the screen the node is on.</summary>
    public string ScreenId { get; init; } = "";
}
