using System;
using System.Collections.Generic;
using System.Globalization;

namespace AmberIndex.Reading;

/// <summary>
/// Collects a document's findings by byte offset, in whatever order they are found, and turns them into
/// <see cref="TokenError"/>s in source order with one forward <see cref="TextPosition"/> pass, so many findings cost
/// one scan of the source.
/// </summary>
internal sealed class ErrorCollector
{
    private readonly List<Finding> findings = [];
    private readonly bool strict;

    public ErrorCollector(bool strict)
    {
        this.strict = strict;
    }

    public int Count => findings.Count;

    /// <summary>Records a finding; its severity follows from the kind's class and the mode (object model section 5).</summary>
    public void Add(TokenErrorKind kind, int offset, string? path, string message) =>
        findings.Add(new Finding(kind, offset, path, message, relatedOffset: -1, messageAfter: null));

    /// <summary>
    /// Records a finding whose message names another position: the message is <paramref name="messageBefore"/>,
    /// then "line L, column C" of <paramref name="relatedOffset"/>, then <paramref name="messageAfter"/>.
    /// </summary>
    public void Add(TokenErrorKind kind, int offset, string? path, string messageBefore, int relatedOffset, string messageAfter) =>
        findings.Add(new Finding(kind, offset, path, messageBefore, relatedOffset, messageAfter));

    /// <summary>
    /// For the findings recorded since <paramref name="since"/> inside <paramref name="span"/>: drops those whose kind
    /// <paramref name="drop"/> selects and gives the rest <paramref name="path"/>.
    /// </summary>
    public void MoveToOwner(int since, Predicate<TokenErrorKind> drop, TextSpan span, string path)
    {
        for (var i = findings.Count - 1; i >= since; i--)
        {
            var finding = findings[i];
            if (finding.Offset < span.Start || finding.Offset >= span.End)
            {
                continue;
            }

            if (drop(finding.Kind))
            {
                findings.RemoveAt(i);
            }
            else
            {
                findings[i] = new Finding(finding.Kind, finding.Offset, path, finding.Message, finding.RelatedOffset, finding.MessageAfter);
            }
        }
    }

    public TokenError[] ToErrors(byte[] source, int contentStart)
    {
        if (findings.Count == 0)
        {
            return [];
        }

        var offsets = new List<int>(findings.Count);
        foreach (var finding in findings)
        {
            offsets.Add(finding.Offset);
            if (finding.RelatedOffset >= 0)
            {
                offsets.Add(finding.RelatedOffset);
            }
        }

        offsets.Sort();
        var lines = new int[offsets.Count];
        var columns = new int[offsets.Count];
        var position = new TextPosition(source, contentStart);
        for (var i = 0; i < offsets.Count; i++)
        {
            (lines[i], columns[i]) = position.MoveTo(offsets[i]);
        }

        // A stable order: by offset, then in the order found, so equal inputs always list equal errors.
        var order = new int[findings.Count];
        for (var i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        Array.Sort(order, (a, b) =>
        {
            var byOffset = findings[a].Offset.CompareTo(findings[b].Offset);
            return byOffset != 0 ? byOffset : a.CompareTo(b);
        });

        var errors = new TokenError[findings.Count];
        for (var i = 0; i < errors.Length; i++)
        {
            var finding = findings[order[i]];
            var at = offsets.BinarySearch(finding.Offset);
            var message = finding.Message;
            if (finding.RelatedOffset >= 0)
            {
                var related = offsets.BinarySearch(finding.RelatedOffset);
                message += "line " + lines[related].ToString(CultureInfo.InvariantCulture)
                    + ", column " + columns[related].ToString(CultureInfo.InvariantCulture) + finding.MessageAfter;
            }

            errors[i] = new TokenError(finding.Kind, Severity(finding.Kind), finding.Path, message, lines[at], columns[at]);
        }

        return errors;
    }

    private TokenErrorSeverity Severity(TokenErrorKind kind) => kind switch
    {
        // Violations: outside the spec but recoverable.
        TokenErrorKind.DuplicateKey or TokenErrorKind.InvalidMember or TokenErrorKind.UnknownProperty =>
            strict ? TokenErrorSeverity.Error : TokenErrorSeverity.Warning,

        // Advisories: spec-valid but questionable, never an error, not even under Strict (A08).
        TokenErrorKind.CaseOnlyNameCollision or TokenErrorKind.EmptyName or TokenErrorKind.IncompleteToken =>
            TokenErrorSeverity.Warning,

        _ => TokenErrorSeverity.Error,
    };

    private readonly struct Finding
    {
        public Finding(TokenErrorKind kind, int offset, string? path, string message, int relatedOffset, string? messageAfter)
        {
            Kind = kind;
            Offset = offset;
            Path = path;
            Message = message;
            RelatedOffset = relatedOffset;
            MessageAfter = messageAfter;
        }

        public TokenErrorKind Kind { get; }

        public int Offset { get; }

        public string? Path { get; }

        public string Message { get; }

        public int RelatedOffset { get; }

        public string? MessageAfter { get; }
    }
}
