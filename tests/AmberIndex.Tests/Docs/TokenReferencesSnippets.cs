using System.Collections.Generic;
using System.IO;
using System.Text;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Docs;

/// <summary>The code of the docs site's token references article (docs/articles/token-references.md), run and checked.</summary>
public sealed class TokenReferencesSnippets
{
    [Fact]
    public void A_content_file_s_references_resolve_through_aliases()
    {
        var folder = Path.GetFullPath("Content/Animations");
        var files = new Dictionary<string, string>
        {
            [Path.GetFullPath("Content/Boss.tokens.json")] = """{ "Shubby": { "Eye": { "SpreadRight": { "$type": "number", "$value": 12 } } } }""",
        };
        Stream Open(string fullPath) => new MemoryStream(Encoding.UTF8.GetBytes(files[fullPath]));
        var log = new List<string>();

        #region resolve
        // The content file's folder, and how to open a file there (omit it to read from disk).
        var context = new TokenReferenceContext(folder, Open);
        context.AddFile(context.SuggestAlias("../Boss.tokens.json"), "../Boss.tokens.json"); // alias "Boss"

        if (TokenReference.TryParse("RelativeX = {Boss:Shubby.Eye.SpreadRight}", out var reference))
        {
            if (context.TryResolveSingle(reference, out float value, out var error))
            {
                log.Add(reference.Property + " = " + value);
            }
            else
            {
                log.Add(error.Kind + ": " + error.Message);
            }
        }
        #endregion

        log.ShouldBe(["RelativeX = 12"]);
        reference.ShouldNotBeNull().ToString().ShouldBe("RelativeX = {Boss:Shubby.Eye.SpreadRight}");
    }
}
