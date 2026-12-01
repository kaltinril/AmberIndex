using System;
using System.IO;
using AmberIndex.Mapping;
using Shouldly;
using Xunit;

namespace AmberIndex.Reflection.Tests.Docs
{
    #region model
    public sealed class Eye
    {
        [TokenName("Spread")]
        public float SpreadRight { get; set; } = 1.5f;
    }

    public sealed class BossEnemyAnimation
    {
        [TokenDescription("Units per second")]
        public double Speed { get; set; } = 120;

        public int Health { get; set; } = 300;

        public TimeSpan Blink { get; set; } = TimeSpan.FromMilliseconds(250);

        public Eye Eye { get; set; } = new Eye();

        [TokenIgnore]
        public double DistanceWalked { get; set; }
    }

    [TokenSerializable(typeof(BossEnemyAnimation))]
    [TokenMappable(typeof(BossEnemyAnimation), File = "bosses.tokens.json", BasePath = "Boss")]
    public static partial class GameTokenContext
    {
    }
    #endregion

    /// <summary>The code of the docs site's mapping article (docs/articles/mapping.md), run and checked.</summary>
    public sealed class MappingSnippets
    {
        [Fact]
        public void ToDocument_writes_the_example_file_byte_for_byte()
        {
            #region write
            var boss = new BossEnemyAnimation();

            TokenDocument document = GameTokenContext.ToDocument(boss);
            string json = document.ToString(); // the text of boss.tokens.json, below
            #endregion

            json.ShouldBe(Text("boss.tokens.json"));
        }

        [Fact]
        public void Update_changes_only_the_values_that_differ()
        {
            string tuned = Text("boss-tuned.tokens.json");
            var file = TokenDocument.Load(tuned);

            #region update
            var boss = new BossEnemyAnimation { Speed = 160 };
            boss.Eye.SpreadRight = 2;

            TokenUpdateResult result = GameTokenContext.Update(file, boss);
            // result.Applied: true
            // result.Changed: Speed, Eye.Spread
            // Phase has no member, so it is kept; every other byte of the file is unchanged.
            #endregion

            result.Applied.ShouldBeTrue();
            result.Changed.ShouldBe(["Speed", "Eye.Spread"]);
            result.Added.ShouldBeEmpty();
            result.Removed.ShouldBeEmpty();
            file.ToString().ShouldBe(tuned.Replace("\"$value\": 120", "\"$value\": 160").Replace("\"$value\": 1.5", "\"$value\": 2"));
        }

        [Fact]
        public void Populate_reads_the_members_below_the_base_path()
        {
            using Stream file = DocExamples.OpenRead("bosses.tokens.json");

            #region populate
            var tokens = new TokenSet();
            tokens.AddLayer(TokenDocument.Load(file)); // bosses.tokens.json

            var boss = new BossEnemyAnimation();
            TokenMappingResult result = GameTokenContext.Populate(boss, tokens, "Boss");

            // boss.Speed: 140, boss.Health: 450, boss.Blink: 180 ms, boss.Eye.SpreadRight: 2.5
            // result.Succeeded: true
            // result.UnmatchedTokens: Boss.Armor (no member reads it)
            #endregion

            boss.Speed.ShouldBe(140);
            boss.Health.ShouldBe(450);
            boss.Blink.ShouldBe(TimeSpan.FromMilliseconds(180));
            boss.Eye.SpreadRight.ShouldBe(2.5f);
            result.Succeeded.ShouldBeTrue();
            result.Errors.ShouldBeEmpty();
            result.UnmatchedMembers.ShouldBeEmpty();
            result.UnmatchedTokens.ShouldBe(["Boss.Armor"]);
            result.AppliedMembers.ShouldBe(
                ["BossEnemyAnimation.Speed", "BossEnemyAnimation.Health", "BossEnemyAnimation.Blink", "BossEnemyAnimation.Eye", "Eye.SpreadRight"]);
        }

        [Fact]
        public void Create_makes_a_new_object_from_the_tokens()
        {
            var tokens = new TokenSet();
            tokens.AddLayer(TokenDocument.Load(DocExamples.OpenRead("bosses.tokens.json")));

            #region create
            TokenMappingResult result = GameTokenContext.Create(tokens, "Boss", out BossEnemyAnimation boss);
            result.ThrowIfFailed(); // throws InvalidOperationException listing the problems, if there are any
            #endregion

            boss.Speed.ShouldBe(140);
            boss.Eye.SpreadRight.ShouldBe(2.5f);
        }

        [Fact]
        public void Bind_keeps_the_object_up_to_date_and_reports_what_does_not_convert()
        {
            var tokens = new TokenSet();
            TokenDocument document = TokenDocument.Load(DocExamples.OpenRead("bosses.tokens.json"));
            tokens.AddLayer(document);
            var boss = new BossEnemyAnimation();

            #region bind
            using TokenBinding binding = GameTokenContext.Bind(boss, tokens, "Boss");

            document.SetValue("Boss.Speed", 175); // or a Reload, or ApplyPendingChanges with a watcher
            // boss.Speed: 175
            // binding.Last.AppliedMembers: BossEnemyAnimation.Speed (only what changed is read again)

            document.SetValue("Boss.Health", 12.5);
            // boss.Health: still 450, since 12.5 is not a whole number
            // binding.Last.Errors[0].Kind: TokenMappingErrorKind.ConversionFailed
            #endregion

            boss.Speed.ShouldBe(175);
            boss.Health.ShouldBe(450);
            binding.Initial.Succeeded.ShouldBeTrue();
            var error = binding.Last.Errors.ShouldHaveSingleItem();
            error.Kind.ShouldBe(TokenMappingErrorKind.ConversionFailed);
            error.Path.ShouldBe("Boss.Health");
            error.Member.ShouldBe("BossEnemyAnimation.Health");
        }

        [Fact]
        public void A_binding_applies_only_the_members_whose_tokens_changed()
        {
            var tokens = new TokenSet();
            TokenDocument document = TokenDocument.Load(DocExamples.OpenRead("bosses.tokens.json"));
            tokens.AddLayer(document);
            var boss = new BossEnemyAnimation();
            using TokenBinding binding = GameTokenContext.Bind(boss, tokens, "Boss");

            document.SetValue("Boss.Speed", 175);

            binding.Last.AppliedMembers.ShouldBe(["BossEnemyAnimation.Speed"]);
        }

        [Fact]
        public void A_disposed_binding_stops_following_the_set()
        {
            var tokens = new TokenSet();
            TokenDocument document = TokenDocument.Load(DocExamples.OpenRead("bosses.tokens.json"));
            tokens.AddLayer(document);
            var boss = new BossEnemyAnimation();
            var binding = GameTokenContext.Bind(boss, tokens, "Boss");

            binding.Dispose();
            document.SetValue("Boss.Speed", 175);

            boss.Speed.ShouldBe(140);
        }

        [Fact]
        public void The_reflection_context_gives_the_generated_results()
        {
            var tokens = new TokenSet();
            tokens.AddLayer(TokenDocument.Load(DocExamples.OpenRead("bosses.tokens.json")));

            #region reflection
            var context = TokenReflectionContext.FromAttributes(typeof(GameTokenContext));

            TokenDocument document = context.ToDocument(new BossEnemyAnimation()); // the same bytes as the generated ToDocument
            TokenMappingResult result = context.Populate(new BossEnemyAnimation(), tokens, "Boss"); // the same result as Populate
            #endregion

            document.ToString().ShouldBe(Text("boss.tokens.json"));
            var generated = new BossEnemyAnimation();
            var expected = GameTokenContext.Populate(generated, tokens, "Boss");
            result.AppliedMembers.ShouldBe(expected.AppliedMembers);
            result.UnmatchedTokens.ShouldBe(expected.UnmatchedTokens);
            result.Errors.ShouldBeEmpty();

            var reflected = new BossEnemyAnimation();
            context.Populate(reflected, tokens, "Boss");
            reflected.Speed.ShouldBe(generated.Speed);
            reflected.Blink.ShouldBe(generated.Blink);
            reflected.Eye.SpreadRight.ShouldBe(generated.Eye.SpreadRight);
        }

        private static string Text(string name)
        {
            using var reader = new StreamReader(DocExamples.OpenRead(name));
            return reader.ReadToEnd();
        }
    }

    /// <summary>Reads the docs site's example token files (docs/articles/examples/), embedded into the test assembly.</summary>
    internal static class DocExamples
    {
        public static Stream OpenRead(string name) =>
            typeof(DocExamples).Assembly.GetManifestResourceStream("DocExamples/" + name)
            ?? throw new ArgumentException($"No docs example named '{name}' embedded from docs/articles/examples/.", nameof(name));
    }
}
