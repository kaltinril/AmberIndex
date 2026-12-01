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
    private readonly List<Demotion> demotions = [];
    private readonly bool strict;

    public ErrorCollector(bool strict)
    {
        this.strict = strict;
    }

    public int Count => findings.Count;

    // How many findings demotions have looked at, so a test can hold the tree builder to linear work on hostile input.
    internal long DemotionVisits { get; private set; }

    /// <summary>Records a finding; its severity follows from the kind's class and the mode (object model section 5).</summary>
    public void Add(TokenErrorKind kind, int offset, object? path, string message) =>
        findings.Add(new Finding(kind, offset, path, message, relatedOffset: -1, messageAfter: null));

    /// <summary>
    /// Records a finding of the Violation class whatever its kind's own class: a warning, an error under
    /// <see cref="TokenLoadOptions.Strict"/>. For <see cref="TokenErrorKind.TypeMismatch"/> from the cheap checks on
    /// official types kept raw (T02.7.3; project_decisions.md, Diagnostics and Strict).
    /// </summary>
    public void AddViolation(TokenErrorKind kind, int offset, object? path, string message) =>
        findings.Add(new Finding(kind, offset, path, message, relatedOffset: -1, messageAfter: null, violation: true));

    /// <summary>
    /// Records a finding whose message names another position: the message is <paramref name="messageBefore"/>,
    /// then "line L, column C" of <paramref name="relatedOffset"/>, then <paramref name="messageAfter"/>.
    /// </summary>
    public void Add(TokenErrorKind kind, int offset, object? path, string messageBefore, int relatedOffset, string messageAfter) =>
        findings.Add(new Finding(kind, offset, path, messageBefore, relatedOffset, messageAfter));

    /// <summary>
    /// Makes the findings recorded from <paramref name="start"/> to <paramref name="end"/>, those of one object, the
    /// findings of raw content: structural ones are dropped, and the lexical ones raw content still gets (duplicate
    /// names, D-07; escaped unpaired surrogates; Strict comments and trailing commas) are given the path of <paramref name="owner"/>.
    /// </summary>
    /// <remarks>
    /// Applied in <see cref="ToErrors"/>, not here. Object ranges nest like the objects, and raw content nested in raw
    /// content is demoted once per level, but only the outermost range decides each finding (same rule, outermost path),
    /// so each finding is looked at once however deep the nesting.
    /// </remarks>
    public void Demote(int start, int end, ObjectNode owner)
    {
        if (start < end)
        {
            demotions.Add(new Demotion(start, end, owner, demotions.Count));
        }
    }

    public TokenError[] ToErrors(byte[] source, int contentStart)
    {
        var findings = this.findings;
        if (ApplyDemotions() > 0)
        {
            findings = new List<Finding>(this.findings.Count);
            foreach (var finding in this.findings)
            {
                if (!finding.Dropped)
                {
                    findings.Add(finding);
                }
            }
        }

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

            var severity = finding.Violation ? Violation() : Severity(finding.Kind);
            errors[i] = new TokenError(finding.Kind, severity, finding.Path, message, lines[at], columns[at]);
        }

        return errors;
    }

    // Returns how many findings were dropped. Ranges are sorted outermost first, so a range inside one already applied
    // is skipped whole.
    private int ApplyDemotions()
    {
        if (demotions.Count == 0)
        {
            return 0;
        }

        // Outermost first. Equal ranges do not occur (the object holding a raw child records a finding about it before the
        // child's range or after it), but List.Sort is unstable, so the later demotion, the outer one, wins a tie.
        demotions.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start)
            : a.End != b.End ? b.End.CompareTo(a.End)
            : b.Order.CompareTo(a.Order));
        var dropped = 0;
        var coveredTo = 0;
        foreach (var demotion in demotions)
        {
            if (demotion.End <= coveredTo)
            {
                continue;
            }

            coveredTo = demotion.End;
            for (var i = demotion.Start; i < demotion.End; i++)
            {
                DemotionVisits++;
                var finding = findings[i];
                if (finding.Kind is TokenErrorKind.DuplicateKey or TokenErrorKind.InvalidUtf8 or TokenErrorKind.StrictJsonViolation)
                {
                    findings[i] = finding.With(demotion.Owner, isDropped: false);
                }
                else
                {
                    findings[i] = finding.With(finding.Path, isDropped: true);
                    dropped++;
                }
            }
        }

        demotions.Clear();
        return dropped;
    }

    private TokenErrorSeverity Severity(TokenErrorKind kind) => kind switch
    {
        // Violations: outside the spec but recoverable.
        TokenErrorKind.DuplicateKey or TokenErrorKind.InvalidMember or TokenErrorKind.UnknownProperty or TokenErrorKind.UnknownType =>
            Violation(),

        // Advisories: spec-valid but questionable, never an error, not even under Strict (A08).
        TokenErrorKind.CaseOnlyNameCollision or TokenErrorKind.EmptyName or TokenErrorKind.IncompleteToken =>
            TokenErrorSeverity.Warning,

        _ => TokenErrorSeverity.Error,
    };

    private readonly struct Demotion
    {
        public Demotion(int start, int end, ObjectNode owner, int order)
        {
            Start = start;
            End = end;
            Owner = owner;
            Order = order;
        }

        public int Start { get; }

        public int End { get; }

        public ObjectNode Owner { get; }

        public int Order { get; }
    }

    private TokenErrorSeverity Violation() => strict ? TokenErrorSeverity.Error : TokenErrorSeverity.Warning;

    private readonly struct Finding
    {
        public Finding(TokenErrorKind kind, int offset, object? path, string message, int relatedOffset, string? messageAfter, bool dropped = false, bool violation = false)
        {
            Dropped = dropped;
            Violation = violation;
            Kind = kind;
            Offset = offset;
            Path = path;
            Message = message;
            RelatedOffset = relatedOffset;
            MessageAfter = messageAfter;
        }

        public TokenErrorKind Kind { get; }

        public int Offset { get; }

        // The path, or the node or token whose path it is, built when the error's Path is read.
        public object? Path { get; }

        public string Message { get; }

        public int RelatedOffset { get; }

        public string? MessageAfter { get; }

        public bool Dropped { get; }

        public bool Violation { get; }

        public Finding With(object? path, bool isDropped) => new(Kind, Offset, path, Message, RelatedOffset, MessageAfter, isDropped, Violation);
    }
}
