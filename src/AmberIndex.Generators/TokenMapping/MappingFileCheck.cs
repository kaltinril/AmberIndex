using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmberIndex.Mapping;
using Microsoft.CodeAnalysis;

namespace AmberIndex.Generators.TokenMapping;

/// <summary>One member as the file check sees it: where it reads, what it expects there, and its group's members.</summary>
internal sealed class CheckMember
{
    public CheckMember(string display, string name, string? alternative, string? absoluteGroup, string expected, CheckMember[] children, SourceSpot spot)
    {
        Display = display;
        Name = name;
        Alternative = alternative;
        AbsoluteGroup = absoluteGroup;
        Expected = expected;
        Children = children;
        Spot = spot;
    }

    public string Display { get; }

    public string Name { get; }

    public string? Alternative { get; }

    public string? AbsoluteGroup { get; }

    // A DTCG type name, Group (an object), Dictionary (a group of entries) or Any (a RawTokenValue).
    public string Expected { get; }

    public CheckMember[] Children { get; }

    public SourceSpot Spot { get; }

    public void AppendKey(StringBuilder key)
    {
        key.Append(Display).Append('\u0001').Append(Name).Append('\u0001').Append(Alternative).Append('\u0001').Append(AbsoluteGroup ?? "\u0002")
            .Append('\u0001').Append(Expected).Append('\u0001').Append(Spot.ToString()).Append('(');
        foreach (var child in Children)
        {
            child.AppendKey(key);
        }

        key.Append(')');
    }
}

/// <summary>A <c>[TokenMappable(..., File = ...)]</c> request: the file, the base path and the members to check, compared by value.</summary>
internal sealed class FileCheck : IEquatable<FileCheck>
{
    public FileCheck(string file, string basePath, bool ignoreCase, CheckMember[] members, SourceSpot spot)
    {
        File = file;
        BasePath = basePath;
        IgnoreCase = ignoreCase;
        Members = members;
        Spot = spot;
        var key = new StringBuilder().Append(file).Append('\u0001').Append(basePath).Append('\u0001').Append(ignoreCase).Append('\u0001').Append(spot.ToString());
        foreach (var member in members)
        {
            member.AppendKey(key);
        }

        Key = key.ToString();
    }

    public const string Group = "Group";
    public const string Dictionary = "Dictionary";
    public const string Any = "Any";

    public string File { get; }

    public string BasePath { get; }

    public bool IgnoreCase { get; }

    public CheckMember[] Members { get; }

    public SourceSpot Spot { get; }

    private string Key { get; }

    public bool Equals(FileCheck? other) => other is not null && Key == other.Key;

    public override bool Equals(object? obj) => Equals(obj as FileCheck);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Key);
}

/// <summary>What the token-to-class generator analyzed for one context: its output and the file checks still to run, compared by value.</summary>
internal sealed class TokenMappingModel : IEquatable<TokenMappingModel>
{
    public TokenMappingModel(MappingOutput output, FileCheck[] checks)
    {
        Output = output;
        Checks = checks;
    }

    public MappingOutput Output { get; }

    public FileCheck[] Checks { get; }

    public bool Equals(TokenMappingModel? other) => other is not null && Output.Equals(other.Output) && Checks.SequenceEqual(other.Checks);

    public override bool Equals(object? obj) => Equals(obj as TokenMappingModel);

    public override int GetHashCode() => Output.GetHashCode();
}

/// <summary>
/// T06.6.3: checks a context's members against the token file it names, read with the core's own reader and matched by
/// the generated mappers' own rules (<see cref="TokenMappingCollector"/>), so the warnings say what a run would find.
/// </summary>
internal static class MappingFileCheck
{
    private const string Category = "AmberIndex.Generators";

    public static readonly DiagnosticDescriptor NoToken = new(
        "AMB0611", "Member has no token in the token file",
        "The member '{0}' has no token at '{1}' in '{2}'; at run time it keeps its value",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor WrongType = new(
        "AMB0612", "Token type does not fit the member",
        "The member '{0}' reads '{1}' in '{2}', which is {3}; the member reads {4}",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor NoFile = new(
        "AMB0613", "Token file is not an additional file",
        "The token file '{0}' is not an AdditionalFiles item of the project, so its members are not checked",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor ManyFiles = new(
        "AMB0615", "Token file matches more than one additional file",
        "The token file '{0}' matches more than one AdditionalFiles item ({1}), so its members are not checked; give File more of the path",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static MappingOutput Finish(TokenMappingModel model, IEnumerable<AdditionalText> files, System.Threading.CancellationToken cancellationToken)
    {
        if (model.Checks.Length == 0 || model.Output.Source is null)
        {
            return model.Output;
        }

        // A file listed twice (a glob and an explicit Include) is one file, not two that match.
        var distinct = files.GroupBy(f => f.Path, StringComparer.Ordinal).Select(g => g.First()).ToList();
        var warnings = new List<DiagnosticInfo>(model.Output.Diagnostics);
        var seen = new HashSet<DiagnosticInfo>();
        foreach (var check in model.Checks)
        {
            var matches = distinct.Where(f => Names(f.Path, check.File)).ToList();
            if (matches.Count > 1)
            {
                warnings.Add(DiagnosticInfo.Create(ManyFiles, check.Spot, check.File, string.Join(", ", matches.Select(f => "'" + f.Path + "'"))));
                continue;
            }

            if (matches.FirstOrDefault()?.GetText(cancellationToken)?.ToString() is not { } text)
            {
                warnings.Add(DiagnosticInfo.Create(NoFile, check.Spot, check.File));
                continue;
            }

            var set = new TokenSet();
            set.AddLayer(TokenDocument.Load(text));
            foreach (var warning in Members(set, set.Scope(check.BasePath), check.Members, check))
            {
                if (seen.Add(warning))
                {
                    warnings.Add(warning);
                }
            }
        }

        return new MappingOutput(model.Output.HintName, model.Output.Source, warnings.ToArray());
    }

    /// <summary>Whether a path ends with the given file path at a folder boundary, ignoring the separator kind.</summary>
    public static bool Names(string path, string file)
    {
        var full = path.Replace('\\', '/');
        var tail = file.Replace('\\', '/').TrimStart('/');
        return full.EndsWith(tail, StringComparison.OrdinalIgnoreCase) && (full.Length == tail.Length || full[full.Length - tail.Length - 1] == '/');
    }

    private static IEnumerable<DiagnosticInfo> Members(TokenSet set, TokenScope scope, CheckMember[] members, FileCheck check)
    {
        foreach (var member in members)
        {
            var group = member.AbsoluteGroup is null ? scope : set.Scope(member.AbsoluteGroup);
            var collector = new TokenMappingCollector(null);
            var parent = member.AbsoluteGroup ?? (scope.Exists ? scope.Path : check.BasePath);
            if (!group.Exists || !collector.Find(group, member.Name, member.Alternative, check.IgnoreCase && member.AbsoluteGroup is null, false, 0, member.Display, out var found))
            {
                yield return DiagnosticInfo.Create(NoToken, member.Spot, member.Display, Join(parent, member.Name), check.File);
                continue;
            }

            var path = Join(parent, found);
            var isGroup = group.HasGroup(found);
            if (member.Expected is FileCheck.Group or FileCheck.Dictionary)
            {
                if (!isGroup)
                {
                    yield return DiagnosticInfo.Create(WrongType, member.Spot, member.Display, path, check.File, "a token", "a group");
                }
                else if (member.Expected == FileCheck.Group)
                {
                    foreach (var warning in Members(set, group.Group(found), member.Children, check))
                    {
                        yield return warning;
                    }
                }

                continue;
            }

            if (isGroup)
            {
                yield return DiagnosticInfo.Create(WrongType, member.Spot, member.Display, path, check.File, "a group", "a token");
            }
            else if (member.Expected != FileCheck.Any && group.TryGetToken(found, out var type, out _, out _) && type != member.Expected)
            {
                yield return DiagnosticInfo.Create(WrongType, member.Spot, member.Display, path, check.File,
                    type is null ? "a token of no determined type" : "a '" + type + "' token", "a '" + member.Expected + "' token");
            }
        }
    }

    private static string Join(string group, string name) => group.Length == 0 ? name : group + "." + name;
}
