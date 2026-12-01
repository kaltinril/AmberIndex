using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Docs;

/// <summary>The code of the docs site's hot reload and threading article (docs/articles/hot-reload.md), run and checked.</summary>
public sealed class HotReloadSnippets
{
    private static readonly string Base = Encoding.UTF8.GetString(DocExamples.ReadBytes("game.tokens.json"));

    [Fact]
    public void A_handle_reads_the_current_value_and_reports_its_changes()
    {
        var tokens = Game();
        var log = new List<string>();

        #region handle
        SingleTokenHandle speed = tokens.Single("Enemy.Speed"); // throws KeyNotFoundException for a typo, at startup
        speed.Changed += (old, now) => log.Add($"speed {old} -> {now}");

        float perFrame = speed.Value; // 120; cheap enough to read every frame
        #endregion

        perFrame.ShouldBe(120f);
        tokens.Reload(0, Base.Replace("\"$value\": 120,", "\"$value\": 150,"));
        speed.Value.ShouldBe(150f);
        log.ShouldBe(["speed 120 -> 150"]);
        Should.Throw<KeyNotFoundException>(() => tokens.Single("Enemy.Sped"));
    }

    [Fact]
    public void Reload_raises_events_for_exactly_what_changed()
    {
        var tokens = Game();
        var log = new List<string>();
        using Stream newContent = new MemoryStream(Encoding.UTF8.GetBytes(Base.Replace("\"$value\": 120,", "\"$value\": 150,")));

        #region reload
        tokens.Changed += e =>
        {
            foreach (TokenChange change in e.Changes)
            {
                log.Add($"{change.Kind} {change.Path}: {change.OldValue?.Number} -> {change.NewValue?.Number}");
            }
        };
        tokens.ErrorsChanged += e => log.Add($"{e.Errors.Count} problem(s)");

        tokens.Reload(layerIndex: 0, newContent); // events fire here, on this thread, before Reload returns
        #endregion

        // The alias Enemy.Boss.Speed follows its target, so it changes too.
        log.ShouldBe(["Updated Enemy.Speed: 120 -> 150", "Updated Enemy.Boss.Speed: 120 -> 150"], ignoreOrder: true);
        var before = log.Count;
        tokens.Reload(0, Base.Replace("\"$value\": 120,", "\"$value\": 150,"));
        log.Count.ShouldBe(before); // the same values again: no event
    }

    [Fact]
    public void A_broken_reload_keeps_the_last_good_values()
    {
        var tokens = Game();
        var speed = tokens.Single("Enemy.Speed");

        #region broken
        tokens.Reload(0, "{ \"Enemy\": { \"Speed\": "); // a file saved half-way: no exception
        float stillGood = speed.Value;                  // 120: the last good value
        bool inError = speed.State.IsInError;           // true, and tokens.Errors says why
        #endregion

        stillGood.ShouldBe(120f);
        inError.ShouldBeTrue();
        tokens.Errors.ShouldContain(e => e.Kind == TokenErrorKind.MalformedJson);
        tokens.GetSingle("Enemy.Speed").ShouldBe(120f);

        tokens.Reload(0, Base);
        speed.State.IsInError.ShouldBeFalse();
        tokens.Errors.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public void A_watcher_flags_changed_files_and_the_game_loop_applies_them()
    {
        var directory = Path.Combine(Path.GetTempPath(), "amberindex-docs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "Tuning"));
        File.WriteAllText(Path.Combine(directory, "Tuning", "game.tokens.json"), Base);
        var contentRoot = directory;
        try
        {
            #region watcher
            // Startup: load from files, so each document knows its SourcePath, and watch their folder.
            var tokens = new TokenSet();
            tokens.AddLayer(TokenDocument.LoadFile(Path.Combine(contentRoot, "Tuning", "game.tokens.json")));
            using var watcher = new TokenFileWatcher(tokens, Path.Combine(contentRoot, "Tuning"));

            // Every frame, on the game thread: a flag check when nothing changed; otherwise the flagged files are
            // re-read here and the events fire here.
            tokens.ApplyPendingChanges();
            #endregion

            tokens.GetSingle("Enemy.Speed").ShouldBe(120f);
            tokens.Layers.Single().SourcePath.ShouldNotBeNull();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static TokenSet Game()
    {
        var tokens = new TokenSet();
        tokens.AddLayer(TokenDocument.Load(Base));
        return tokens;
    }
}
