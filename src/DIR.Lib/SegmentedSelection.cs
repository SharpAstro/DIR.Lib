using System;
using System.Collections.Generic;

namespace DIR.Lib;

/// <summary>The selection rule of <c>Builder.SegmentedMany</c>: what a press does to the caller's set of chosen values.</summary>
public static class SegmentedSelection
{
    /// <summary>
    /// The set after <paramref name="value"/> is pressed with <paramref name="modifiers"/>: a plain press chooses only that value;
    /// Shift or Ctrl adds the value when it is absent and removes it when present. Returns a new set; <paramref name="chosen"/> is not changed.
    /// </summary>
    public static HashSet<T> Next<T>(IReadOnlySet<T> chosen, T value, InputModifier modifiers)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        var comparer = (chosen as HashSet<T>)?.Comparer;
        if ((modifiers & (InputModifier.Shift | InputModifier.Ctrl)) == 0) return new HashSet<T>([value], comparer);
        var next = new HashSet<T>(chosen, comparer);
        if (!next.Remove(value)) next.Add(value);
        return next;
    }
}
