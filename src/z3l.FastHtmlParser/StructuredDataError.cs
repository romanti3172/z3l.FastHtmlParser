namespace z3l.FastHtmlParser;

/// <summary>A block of structured data that could not be read, even after the usual mistakes of sites were put right.</summary>
public sealed class StructuredDataError
{
    internal StructuredDataError(StructuredDataSource source, int position, string message)
    {
        Source = source;
        Position = position;
        Message = message;
    }

    /// <summary>The kind of the block.</summary>
    public StructuredDataSource Source { get; }

    /// <summary>Where the block starts in the page: the index of the char of <c>&lt;script</c>.</summary>
    public int Position { get; }

    /// <summary>What is wrong, as the JSON reader said it.</summary>
    public string Message { get; }

    /// <inheritdoc/>
    public override string ToString() => $"{Source} at {Position}: {Message}";
}
