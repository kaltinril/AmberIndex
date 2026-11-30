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

    private readonly Dictionary<int, ContainerLayout> containers;

    private DocumentFormatting(FormattingProfile profile, Dictionary<int, ContainerLayout> containers)
    {
        Profile = profile;
        this.containers = containers;
    }

    /// <summary>Gets the style of the document as a whole.</summary>
    public FormattingProfile Profile { get; }

    /// <summary>Infers the formatting of <paramref name="source"/>, a document's bytes including any BOM.</summary>
    public static DocumentFormatting Infer(ReadOnlySpan<byte> source)
    {
        var contentStart = source.Length >= 3 && source[0] == 0xEF && source[1] == 0xBB && source[2] == 0xBF ? 3 : 0;
        var content = source.Slice(contentStart);
        var state = new PassState();
        var stack = new List<Frame>();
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
                        stack.Add(new Frame(start, type == JsonTokenType.StartObject, LineIndent(content, state), state.Lines));
                        break;

                    case JsonTokenType.EndObject:
                    case JsonTokenType.EndArray:
                        var frame = stack[stack.Count - 1];
                        stack.RemoveAt(stack.Count - 1);
                        Close(content, frame, previousEnd, start, state);
                        state.Containers[contentStart + frame.Start] = frame.Layout!;
                        if (stack.Count == 0)
                        {
                            state.Root ??= frame.Layout;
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

        return new DocumentFormatting(BuildProfile(source, state), state.Containers);
    }

    /// <summary>
    /// Returns how a new member of the object or array whose opening brace or bracket is at <paramref name="containerStart"/>
    /// (a byte offset into the source, counting any BOM) is written.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">No complete object or array opens at that offset.</exception>
    public InsertionFormat ForInsertion(int containerStart)
    {
        if (!containers.TryGetValue(containerStart, out var layout))
        {
            throw new ArgumentOutOfRangeException(nameof(containerStart), "No object or array opens at this offset.");
        }

        var empty = layout.MemberCount == 0;
        return new InsertionFormat(
            layout.MemberIndent ?? layout.OpenIndent + Profile.IndentUnit,
            layout.ClosingIndent ?? layout.OpenIndent,
            layout.Newline ?? Profile.Newline,
            layout.NameSeparator ?? Profile.NameSeparator,
            layout.InlineGap ?? Profile.InlineGap,
            layout.SingleLine,
            memberOnOwnLine: !layout.SingleLine || (empty && !Profile.Compact),
            empty ? Profile.TrailingCommas : layout.TrailingComma);
    }

    private static FormattingProfile BuildProfile(ReadOnlySpan<byte> source, PassState state)
    {
        var defaults = FormattingProfile.Default;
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
            trailingCommas: state.WithTrailingComma > state.WithoutTrailingComma,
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

    // Counts the line breaks between two tokens and remembers where the current line starts. Tokens never hold a raw
    // line break, so these gaps see every one up to the last token read.
    private static void ScanGap(ReadOnlySpan<byte> content, int from, int to, PassState state)
    {
        for (var i = from; i < to; i++)
        {
            var b = content[i];
            if (b != (byte)'\n' && b != (byte)'\r')
            {
                continue;
            }

            var crlf = b == (byte)'\r' && i + 1 < content.Length && content[i + 1] == (byte)'\n';
            i += crlf ? 1 : 0;
            state.Lines++;
            state.LineStart = i + 1;
            state.LineIndentEnd = -1;
        }
    }

    private static void AddMember(ReadOnlySpan<byte> content, Frame frame, int gapStart, int memberStart, PassState state)
    {
        var gap = content.Slice(gapStart, memberStart - gapStart);
        var newline = LastNewline(gap);
        if (newline is not null)
        {
            frame.Newline = newline;
        }

        if (frame.MemberCount > 0 && newline is null && gap.IndexOf((byte)'/') < 0)
        {
            var afterComma = gap.Slice(gap.IndexOf((byte)',') + 1);
            frame.InlineGap = Text(afterComma);
            state.InlineGaps.Add(frame.InlineGap, memberStart);
        }

        if (IndentEnd(content, state) == memberStart)
        {
            frame.MemberIndent = Text(content.Slice(state.LineStart, memberStart - state.LineStart));
        }

        frame.MemberCount++;
    }

    private static void AddSeparator(ReadOnlySpan<byte> content, Frame frame, int valueStart, PassState state)
    {
        var separator = content.Slice(frame.NameEnd, valueStart - frame.NameEnd);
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
            frame.NameSeparator = Text(separator);
            state.Separators.Add(frame.NameSeparator, valueStart);
        }
    }

    private static void Close(ReadOnlySpan<byte> content, Frame frame, int gapStart, int closeStart, PassState state)
    {
        var gap = content.Slice(gapStart, closeStart - gapStart);
        frame.Newline = LastNewline(gap) ?? frame.Newline;
        var trailingComma = frame.MemberCount > 0 && HasCommaOutsideComments(gap);
        var openIndent = frame.OpenIndent;
        var closingIndent = IndentEnd(content, state) == closeStart ? Text(content.Slice(state.LineStart, closeStart - state.LineStart)) : null;

        frame.Layout = new ContainerLayout(
            openIndent,
            closingIndent,
            frame.MemberIndent,
            frame.Newline,
            frame.NameSeparator,
            frame.InlineGap,
            frame.MemberCount,
            trailingComma,
            singleLine: state.Lines == frame.LinesAtOpen);

        if (frame.MemberCount > 0)
        {
            if (trailingComma)
            {
                state.WithTrailingComma++;
            }
            else
            {
                state.WithoutTrailingComma++;
            }
        }

        var memberIndent = frame.MemberIndent;
        if (memberIndent is not null && memberIndent.Length > openIndent.Length && memberIndent.StartsWith(openIndent, StringComparison.Ordinal))
        {
            state.IndentUnits.Add(memberIndent.Substring(openIndent.Length), frame.Start);
        }
    }

    // The indentation of the line the current token is on.
    private static string LineIndent(ReadOnlySpan<byte> content, PassState state) =>
        Text(content.Slice(state.LineStart, IndentEnd(content, state) - state.LineStart));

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

    // Every byte passed here is ASCII whitespace or punctuation, so each byte is one char.
    private static string Text(ReadOnlySpan<byte> ascii)
    {
        if (ascii.IsEmpty)
        {
            return string.Empty;
        }

        var chars = new char[ascii.Length];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = (char)ascii[i];
        }

        return new string(chars);
    }

    private sealed class ContainerLayout
    {
        public ContainerLayout(
            string openIndent,
            string? closingIndent,
            string? memberIndent,
            string? newline,
            string? nameSeparator,
            string? inlineGap,
            int memberCount,
            bool trailingComma,
            bool singleLine)
        {
            OpenIndent = openIndent;
            ClosingIndent = closingIndent;
            MemberIndent = memberIndent;
            Newline = newline;
            NameSeparator = nameSeparator;
            InlineGap = inlineGap;
            MemberCount = memberCount;
            TrailingComma = trailingComma;
            SingleLine = singleLine;
        }

        public string OpenIndent { get; }

        public string? ClosingIndent { get; }

        public string? MemberIndent { get; }

        public string? Newline { get; }

        public string? NameSeparator { get; }

        public string? InlineGap { get; }

        public int MemberCount { get; }

        public bool TrailingComma { get; }

        public bool SingleLine { get; }
    }

    // An open container while the pass is inside it; each field holds its last member's sample.
    private sealed class Frame
    {
        public Frame(int start, bool isObject, string openIndent, int linesAtOpen)
        {
            Start = start;
            IsObject = isObject;
            OpenIndent = openIndent;
            LinesAtOpen = linesAtOpen;
        }

        public int Start { get; }

        public bool IsObject { get; }

        public string OpenIndent { get; }

        public int LinesAtOpen { get; }

        public int NameEnd { get; set; }

        public int MemberCount { get; set; }

        public string? MemberIndent { get; set; }

        public string? Newline { get; set; }

        public string? NameSeparator { get; set; }

        public string? InlineGap { get; set; }

        public ContainerLayout? Layout { get; set; }
    }

    private sealed class PassState
    {
        public Dictionary<int, ContainerLayout> Containers { get; } = new();

        public Tally IndentUnits { get; } = new();

        public Tally Separators { get; } = new();

        public Tally InlineGaps { get; } = new();

        public ContainerLayout? Root { get; set; }

        public int WithTrailingComma { get; set; }

        public int WithoutTrailingComma { get; set; }

        public int Lines { get; set; }

        public int LineStart { get; set; }

        public int LineIndentEnd { get; set; } = -1;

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
