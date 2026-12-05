using System.Collections.Generic;

namespace DIR.Lib.Html
{
    /// <summary>The one table of property names the first HTML subset knows. Any other name is a problem at its
    /// declaration (margin and its sides, padding-top and the other padding sides, float, top/left/right/bottom,
    /// z-index, animation, transition, per-side border properties, anything unknown).</summary>
    internal static class CssProperties
    {
        public static readonly string[] Names =
        {
            "color", "font-size", "font-weight", "font-family", "text-align", "display", "flex-direction", "gap",
            "flex-grow", "justify-content", "align-items", "width", "height", "padding", "background-color",
            "background", "border", "border-width", "border-style", "border-color", "border-radius", "grid-template-columns", "flex-wrap", "position", "inset", "box-sizing",
        };

        /// <summary>The properties a child takes from its parent when it declares none, as CSS does.</summary>
        public static readonly string[] Inherited = { "color", "font-size", "font-weight", "font-family", "text-align" };

        private static readonly HashSet<string> NameSet = new HashSet<string>(Names);
        private static readonly HashSet<string> InheritedSet = new HashSet<string>(Inherited);

        public static bool IsKnown(string name) => NameSet.Contains(name);

        public static bool IsInherited(string name) => InheritedSet.Contains(name);
    }
}
