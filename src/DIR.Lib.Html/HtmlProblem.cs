namespace DIR.Lib.Html
{
    /// <summary>One problem found in the HTML or a stylesheet, with where it is (1-based line and column).</summary>
    public sealed class HtmlProblem
    {
        public HtmlProblem(string? file, int line, int column, string subject, string message)
        {
            File = file;
            Line = line;
            Column = column;
            Subject = subject;
            Message = message;
        }

        /// <summary>Null for the HTML document, the href for a linked stylesheet.</summary>
        public string? File { get; }

        public int Line { get; }

        public int Column { get; }

        /// <summary>The element, attribute, property or selector the problem names.</summary>
        public string Subject { get; }

        public string Message { get; }

        public override string ToString() => (File ?? "html") + ":" + Line + ":" + Column + ": " + Message;
    }
}
