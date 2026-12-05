using System.Collections.Generic;

namespace DIR.Lib.Html
{
    /// <summary>A place in a source: the file (null for the HTML document), and 1-based line and column.</summary>
    internal readonly record struct Loc(string? File, int Line, int Column)
    {
        public HtmlProblem Problem(string subject, string message) => new HtmlProblem(File, Line, Column, subject, message);
    }

    /// <summary>Text plus the map from an offset in it to a <see cref="Loc"/>. A text that sits inside another
    /// (a style element, a style attribute) starts at that place, so positions land in the outer source.</summary>
    internal sealed class SourceText
    {
        private readonly List<int> _lineStarts = new List<int> { 0 };
        private readonly string? _file;
        private readonly int _baseLine;
        private readonly int _baseColumn;

        public SourceText(string text, Loc start)
        {
            Text = text;
            _file = start.File;
            _baseLine = start.Line;
            _baseColumn = start.Column;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n')
                {
                    _lineStarts.Add(i + 1);
                }
            }
        }

        public string Text { get; }

        public Loc At(int offset)
        {
            var lo = 0;
            var hi = _lineStarts.Count - 1;
            while (lo < hi)
            {
                var mid = (lo + hi + 1) / 2;
                if (_lineStarts[mid] <= offset)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            var column = offset - _lineStarts[lo] + 1;
            if (lo == 0)
            {
                column += _baseColumn - 1;
            }

            return new Loc(_file, _baseLine + lo, column);
        }
    }
}
