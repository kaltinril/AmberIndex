using System;
using System.Collections.Generic;
using System.Text.Json;
using AmberIndex.Reading;

namespace AmberIndex.Writing;

/// <summary>
/// Infers how new text should look from a document's source bytes alone (F03.4): the document's
/// <see cref="FormattingProfile"/> and, for every object and array, what its own members show. Containers are keyed by the
/// byte offset of their opening brace or bracket, so the token tree can ask about any container it holds a span for.
/// </summary>
/// <remarks>
/// Rules (project_decisions.md, Architecture): every whole-document style is a majority vote with ties going to the
/// earliest sample; a container's own members beat the document, and among them the last one wins; a sample holding a
/// comment or a line break where it should not is skipped. Malformed input never throws: whatever was read before the
/// error is used and the rest falls back to <see cref="FormattingProfile.Default"/>.
/// </remarks>
internal sealed class DocumentFormatting
{
    private const string Lf = "\n";
    private const string CrLf = "\r\n";
    private const string Cr = "\r";
    private const string WithComma = ",";
    private const string WithoutComma = "";

    // In order of their opening offsets, which is the order the pass meets them; looked up by binary search.
    private readonly List<Container> containers;
    private readonly int contentStart;

    private DocumentFormatting(FormattingProfile profile, List<Container> containers, int contentStart)
    {
        Profile = profile;
        this.containers = containers;
        this.contentStart = contentStart;
    }

    /// <summary>Gets the style of the document as a whole.</summary>
    public FormattingProfile Profile { get; }

    /// <summary>Infers the formatting of <paramref name="source"/>, a document's bytes including any BOM.</summary>
    public static DocumentFormatting Infer(ReadOnlySpan<byte> source) => Infer(source, FormattingProfile.Default);

    /// <summary>
    /// Infers the formatting of <paramref name="source"/>, taking from <paramref name="fallback"/> every style the bytes
    /// give no sample of (the formatting a created document was given, F03.9).
    /// </summary>
    public static DocumentFormatting Infer(ReadOnlySpan<byte> source, FormattingProfile fallback)
    {
        var contentStart = source.Length >= 3 && source[0] == 0xEF && source[1] == 0xBB && source[2] == 0xBF ? 3 : 0;
        var content = source.Slice(contentStart);
        var state = new PassState();
        var stack = new List<Container>();
        var reader = new Utf8JsonReader(content, new JsonReaderOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            MaxDepth = DocumentReader.MaxDepth + 1,
        });

        var previousEnd = 0;
        try
        {
            while (reader.Read())
            {
                var start = (int)reader.TokenStartIndex;
                var type = reader.TokenType;
                ScanGap(content, previousEnd, start, state);

                var parent = stack.Count > 0 ? stack[stack.Count - 1] : null;
                if (parent is not null)
                {
                    if (parent.IsObject ? type == JsonTokenType.PropertyName : type != JsonTokenType.EndArray)
                    {
                        AddMember(content, parent, previousEnd, start, state);
                    }
                    else if (parent.IsObject && type != JsonTokenType.EndObject)
                    {
                        AddSeparator(content, parent, start, state);
                    }
                }

                switch (type)
                {
                    case JsonTokenType.StartObject:
                    case JsonTokenType.StartArray:
                        var opened = Open(content, parent, start, type == JsonTokenType.StartObject, state);
                        stack.Add(opened);
                        state.Containers.Add(opened);
                        break;

                    case JsonTokenType.EndObject:
                    case JsonTokenType.EndArray:
                        var container = stack[stack.Count - 1];
                        stack.RemoveAt(stack.Count - 1);
                        Close(content, container, previousEnd, start, state);
                        if (stack.Count == 0)
                        {
                            state.Root ??= container;
                        }

                        break;

                    case JsonTokenType.PropertyName:
                        parent!.NameEnd = start + reader.ValueSpan.Length + 2;
                        break;
                }

                previousEnd = start + TokenLength(ref reader);
            }
        }
        catch (JsonException)
        {
            // A malformed document has no edits to format; what was read so far still informs the profile.
        }

        return new DocumentFormatting(BuildProfile(source, state, fallback), state.Containers, contentStart);
    }

    /// <summary>
    /// Returns how a new member of the object or array whose opening brace or bracket is at <paramref name="containerStart"/>
    /// (a byte offset into the source, counting any BOM) is written.
    /// </summary>
    /// <remarks>
    /// A container that spans lines is written expanded even when none of its members starts its own line (a hugging
    /// <c>}, {</c> layout): the new member goes on its own line, one document indent unit past the opening line.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">No complete object or array opens at that offset.</exception>
    public InsertionFormat ForInsertion(int containerStart)
    {
        var container = Find(containerStart - contentStart);
        if (container is null || !container.Closed)
        {
            throw new ArgumentOutOfRangeException(nameof(containerStart), "No object or array opens at this offset.");
        }

        var empty = container.MemberCount == 0;
        return new InsertionFormat(
            container.MemberIndent ?? container.OpenIndent + Profile.IndentUnit,
            container.ClosingIndent ?? container.OpenIndent,
            container.Newline ?? Profile.Newline,
            container.NameSeparator ?? Profile.NameSeparator,
            container.InlineGap ?? Profile.InlineGap,
            container.SingleLine,
            memberOnOwnLine: !container.SingleLine || (empty && !Profile.Compact),
            empty ? Profile.TrailingCommas : container.TrailingComma);
    }

    private Container? Find(int start)
    {
        var low = 0;
        var high = containers.Count - 1;
        while (low <= high)
        {
            var middle = low + ((high - low) / 2);
            var candidate = containers[middle];
            if (candidate.Start == start)
            {
                return candidate;
            }

            if (candidate.Start < start)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return null;
    }

    private static FormattingProfile BuildProfile(ReadOnlySpan<byte> source, PassState state, FormattingProfile defaults)
    {
        var separator = state.Separators.Winner() ?? defaults.NameSeparator;

        // A file with no same-line comma to copy writes one like its colon: "a": 1, "b" or "a":1,"b".
        var inlineGap = state.InlineGaps.Winner() ?? (separator.EndsWith(" ", StringComparison.Ordinal) ? " " : string.Empty);
        var root = state.Root;
        var last = source.Length > 0 ? source[source.Length - 1] : (byte)0;
        return new FormattingProfile(
            state.IndentUnits.Winner() ?? defaults.IndentUnit,
            NewlineVote(source).Winner() ?? defaults.Newline,
            separator,
            inlineGap,
            compact: root is not null && root.MemberCount > 0 && root.SingleLine,
            trailingCommas: (state.TrailingCommas.Winner() ?? WithoutComma) == WithComma,
            finalNewline: last is (byte)'\n' or (byte)'\r');
    }

    private static Tally NewlineVote(ReadOnlySpan<byte> source)
    {
        var tally = new Tally();
        for (var i = 0; i < source.Length; i++)
        {
            if (source[i] == (byte)'\n')
            {
                tally.Add(Lf, i);
            }
            else if (source[i] == (byte)'\r')
            {
                var crlf = i + 1 < source.Length && source[i + 1] == (byte)'\n';
                tally.Add(crlf ? CrLf : Cr, i);
                i += crlf ? 1 : 0;
            }
        }

        return tally;
    }

    // Counts the line breaks between two tokens and remembers where the current line starts, and whether it starts inside a
    // block comment. Tokens never hold a raw line break, and a comment always lies inside one gap, so these gaps see every
    // line break up to the last token read.
    private static void ScanGap(ReadOnlySpan<byte> content, int from, int to, PassState state)
    {
        for (var i = from; i < to; i++)
        {
            var b = content[i];
            if (b == (byte)'/' && i + 1 < to && content[i + 1] == (byte)'/')
            {
                while (i + 1 < to && content[i + 1] is not ((byte)'\n' or (byte)'\r'))
                {
                    i++;
                }
            }
            else if (b == (byte)'/' && i + 1 < to && content[i + 1] == (byte)'*')
            {
                // A line that starts inside the comment takes the indent of the line the comment opened on.
                var (indentStart, indentEnd) = EffectiveIndent(content, state);
                for (i += 2; i + 1 < to && !(content[i] == (byte)'*' && content[i + 1] == (byte)'/'); i++)
                {
                    if (content[i] is (byte)'\n' or (byte)'\r')
                    {
                        i = NewLine(content, i, state);
                        state.LineStartsInComment = true;
                        state.CommentIndentStart = indentStart;
                        state.CommentIndentEnd = indentEnd;
                    }
                }

                i++;
            }
            else if (b is (byte)'\n' or (byte)'\r')
            {
                i = NewLine(content, i, state);
                state.LineStartsInComment = false;
            }
        }
    }

    // Records the line break at i and returns the index of its last byte.
    private static int NewLine(ReadOnlySpan<byte> content, int i, PassState state)
    {
        var crlf = content[i] == (byte)'\r' && i + 1 < content.Length && content[i + 1] == (byte)'\n';
        i += crlf ? 1 : 0;
        state.Lines++;
        state.LineStart = i + 1;
        state.LineIndentEnd = -1;
        return i;
    }

    private static Container Open(ReadOnlySpan<byte> content, Container? parent, int start, bool isObject, PassState state)
    {
        // Whitespace at the start of a line inside a block comment belongs to the comment, so the opening line's indent is
        // unknown there: it casts no indent-unit vote and falls back to the parent's member indent or the comment's line.
        string openIndent;
        var known = !state.LineStartsInComment;
        if (known)
        {
            openIndent = state.Intern(content.Slice(state.LineStart, IndentEnd(content, state) - state.LineStart));
        }
        else
        {
            openIndent = parent?.MemberIndent
                ?? state.Intern(content.Slice(state.CommentIndentStart, state.CommentIndentEnd - state.CommentIndentStart));
        }

        return new Container(start, isObject, openIndent, known, state.Lines);
    }

    private static void AddMember(ReadOnlySpan<byte> content, Container container, int gapStart, int memberStart, PassState state)
    {
        var gap = content.Slice(gapStart, memberStart - gapStart);
        var newline = LastNewline(gap);
        if (newline is not null)
        {
            container.Newline = newline;
        }

        if (container.MemberCount > 0 && newline is null && gap.IndexOf((byte)'/') < 0)
        {
            container.InlineGap = state.Intern(gap.Slice(gap.IndexOf((byte)',') + 1));
            state.InlineGaps.Add(container.InlineGap, memberStart);
        }

        if (StartsLine(content, memberStart, state))
        {
            container.MemberIndent = state.Intern(content.Slice(state.LineStart, memberStart - state.LineStart));
        }

        container.MemberCount++;
    }

    private static void AddSeparator(ReadOnlySpan<byte> content, Container container, int valueStart, PassState state)
    {
        var separator = content.Slice(container.NameEnd, valueStart - container.NameEnd);
        var colons = 0;
        foreach (var b in separator)
        {
            if (b == (byte)':')
            {
                colons++;
            }
            else if (b is not ((byte)' ' or (byte)'\t'))
            {
                return;
            }
        }

        if (colons == 1)
        {
            container.NameSeparator = state.Intern(separator);
            state.Separators.Add(container.NameSeparator, valueStart);
        }
    }

    private static void Close(ReadOnlySpan<byte> content, Container container, int gapStart, int closeStart, PassState state)
    {
        var gap = content.Slice(gapStart, closeStart - gapStart);
        container.Newline = LastNewline(gap) ?? container.Newline;
        container.TrailingComma = container.MemberCount > 0 && HasCommaOutsideComments(gap);
        container.SingleLine = state.Lines == container.LinesAtOpen;
        container.Closed = true;
        if (StartsLine(content, closeStart, state))
        {
            container.ClosingIndent = state.Intern(content.Slice(state.LineStart, closeStart - state.LineStart));
        }

        if (container.MemberCount > 0)
        {
            state.TrailingCommas.Add(container.TrailingComma ? WithComma : WithoutComma, container.Start);
        }

        var openIndent = container.OpenIndent;
        var memberIndent = container.MemberIndent;
        if (container.OpenIndentKnown
            && memberIndent is not null
            && memberIndent.Length > openIndent.Length
            && memberIndent.StartsWith(openIndent, StringComparison.Ordinal))
        {
            state.IndentUnits.Add(state.Intern(memberIndent.AsSpan(openIndent.Length)), container.Start);
        }
    }

    private static bool StartsLine(ReadOnlySpan<byte> content, int offset, PassState state) =>
        !state.LineStartsInComment && IndentEnd(content, state) == offset;

    // The indent of the current line as a span of content: its own leading whitespace, or the indent of the line its
    // block comment opened on when it starts inside one.
    private static (int Start, int End) EffectiveIndent(ReadOnlySpan<byte> content, PassState state) =>
        state.LineStartsInComment
            ? (state.CommentIndentStart, state.CommentIndentEnd)
            : (state.LineStart, IndentEnd(content, state));

    // The end of the current line's leading spaces and tabs, found once per line so a long single-line file stays linear.
    private static int IndentEnd(ReadOnlySpan<byte> content, PassState state)
    {
        if (state.LineIndentEnd < 0)
        {
            var i = state.LineStart;
            while (i < content.Length && content[i] is (byte)' ' or (byte)'\t')
            {
                i++;
            }

            state.LineIndentEnd = i;
        }

        return state.LineIndentEnd;
    }

    private static string? LastNewline(ReadOnlySpan<byte> gap)
    {
        var i = gap.LastIndexOfAny((byte)'\n', (byte)'\r');
        if (i < 0)
        {
            return null;
        }

        return gap[i] == (byte)'\r' ? Cr : i > 0 && gap[i - 1] == (byte)'\r' ? CrLf : Lf;
    }

    // A gap between tokens holds only whitespace, commas, colons and comments, so a slash always starts a comment.
    private static bool HasCommaOutsideComments(ReadOnlySpan<byte> gap)
    {
        for (var i = 0; i < gap.Length; i++)
        {
            if (gap[i] == (byte)',')
            {
                return true;
            }

            if (gap[i] == (byte)'/' && i + 1 < gap.Length)
            {
                if (gap[i + 1] == (byte)'/')
                {
                    while (i < gap.Length && gap[i] is not ((byte)'\n' or (byte)'\r'))
                    {
                        i++;
                    }
                }
                else if (gap[i + 1] == (byte)'*')
                {
                    i += 2;
                    while (i + 1 < gap.Length && !(gap[i] == (byte)'*' && gap[i + 1] == (byte)'/'))
                    {
                        i++;
                    }

                    i++;
                }
            }
        }

        return false;
    }

    // Spans end at TokenStartIndex plus the value length (plus the quotes of strings and names), never at BytesConsumed.
    private static int TokenLength(ref Utf8JsonReader reader) => reader.TokenType switch
    {
        JsonTokenType.String or JsonTokenType.PropertyName => reader.ValueSpan.Length + 2,
        JsonTokenType.StartObject or JsonTokenType.EndObject or JsonTokenType.StartArray or JsonTokenType.EndArray => 1,
        _ => reader.ValueSpan.Length,
    };

    // One object or array: fixed at its opening brace, filled in by its members (each sample is its last member's) and
    // completed at its closing brace.
    private sealed class Container
    {
        public Container(int start, bool isObject, string openIndent, bool openIndentKnown, int linesAtOpen)
        {
            Start = start;
            IsObject = isObject;
            OpenIndent = openIndent;
            OpenIndentKnown = openIndentKnown;
            LinesAtOpen = linesAtOpen;
        }

        public int Start { get; }

        public bool IsObject { get; }

        public string OpenIndent { get; }

        public bool OpenIndentKnown { get; }

        public int LinesAtOpen { get; }

        public int NameEnd { get; set; }

        public int MemberCount { get; set; }

        public string? MemberIndent { get; set; }

        public string? ClosingIndent { get; set; }

        public string? Newline { get; set; }

        public string? NameSeparator { get; set; }

        public string? InlineGap { get; set; }

        public bool TrailingComma { get; set; }

        public bool SingleLine { get; set; }

        // Only a container whose closing brace was read is complete; malformed input can leave some open.
        public bool Closed { get; set; }
    }

    private sealed class PassState
    {
        // Indents, separators and gaps repeat on almost every line, so each distinct text is made into a string once.
        private readonly Dictionary<int, string> texts = new();

        public List<Container> Containers { get; } = new();

        public Tally IndentUnits { get; } = new();

        public Tally Separators { get; } = new();

        public Tally InlineGaps { get; } = new();

        public Tally TrailingCommas { get; } = new();

        public Container? Root { get; set; }

        public int Lines { get; set; }

        public int LineStart { get; set; }

        public int LineIndentEnd { get; set; } = -1;

        public bool LineStartsInComment { get; set; }

        public int CommentIndentStart { get; set; }

        public int CommentIndentEnd { get; set; }

        // Every byte passed here is ASCII whitespace or punctuation, so each byte is one char.
        public string Intern(ReadOnlySpan<byte> ascii)
        {
            var hash = 17;
            foreach (var b in ascii)
            {
                hash = unchecked((hash * 31) + b);
            }

            if (texts.TryGetValue(hash, out var text) && Matches(text, ascii))
            {
                return text;
            }

            var chars = new char[ascii.Length];
            for (var i = 0; i < chars.Length; i++)
            {
                chars[i] = (char)ascii[i];
            }

            text = new string(chars);
            texts[hash] = text;
            return text;
        }

        public string Intern(ReadOnlySpan<char> ascii)
        {
            var hash = 17;
            foreach (var c in ascii)
            {
                hash = unchecked((hash * 31) + c);
            }

            if (texts.TryGetValue(hash, out var text) && text.AsSpan().SequenceEqual(ascii))
            {
                return text;
            }

            text = ascii.ToString();
            texts[hash] = text;
            return text;
        }

        private static bool Matches(string text, ReadOnlySpan<byte> ascii)
        {
            if (text.Length != ascii.Length)
            {
                return false;
            }

            for (var i = 0; i < ascii.Length; i++)
            {
                if (text[i] != ascii[i])
                {
                    return false;
                }
            }

            return true;
        }
    }

    // Counts samples; the most frequent wins and a tie goes to the one seen at the earliest position.
    private sealed class Tally
    {
        private readonly Dictionary<string, (int Count, int First)> counts = new(StringComparer.Ordinal);

        public void Add(string value, int position)
        {
            counts[value] = counts.TryGetValue(value, out var entry)
                ? (entry.Count + 1, Math.Min(entry.First, position))
                : (1, position);
        }

        public string? Winner()
        {
            string? winner = null;
            (int Count, int First) best = (0, int.MaxValue);
            foreach (var pair in counts)
            {
                if (pair.Value.Count > best.Count || (pair.Value.Count == best.Count && pair.Value.First < best.First))
                {
                    winner = pair.Key;
                    best = pair.Value;
                }
            }

            return winner;
        }
    }
}
