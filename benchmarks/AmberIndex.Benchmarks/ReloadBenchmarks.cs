using System;
using System.IO;
using AmberIndex.Benchmarks.Support;
using BenchmarkDotNet.Attributes;

namespace AmberIndex.Benchmarks;

/// <summary>
/// <see cref="TokenSet.Reload(int, Stream)"/> of a large layer: with one number changed (alternating between two
/// versions, so every reload changes one value and raises one set event and one handle event), and with the same bytes
/// (no resolved value changes, so no event).
/// </summary>
[MemoryDiagnoser]
public class ReloadBenchmarks
{
    private TokenSet _tokens = new();
    private MemoryStream _original = new();
    private MemoryStream _changed = new();
    private bool _flip;

    [Params(LoadInput.Tokens5000, LoadInput.Tokens50000)]
    public LoadInput Input { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var bytes = SyntheticTokenFile.Generate(Input == LoadInput.Tokens5000 ? 5_000 : 50_000);
        var path = SyntheticTokenFile.FindFrom(bytes, Input == LoadInput.Tokens5000 ? 2_500 : 25_000, SyntheticTokenKind.Number);
        var edited = TokenDocument.Load(bytes);
        if (!edited.SetValue(path, 123.25).Applied)
        {
            throw new InvalidOperationException("The changed version could not be written.");
        }

        _original = new MemoryStream(bytes, writable: false);
        _changed = new MemoryStream(edited.ToUtf8Bytes(), writable: false);
        _tokens = new TokenSet();
        _tokens.AddLayer(TokenDocument.Load(bytes));
        var handle = _tokens.Single(path);
        var events = 0;
        _tokens.Changed += _ => events++;
        handle.Changed += (_, _) => events++;

        ReloadOneChange();
        if (events != 2 || handle.Value != 123.25f)
        {
            throw new InvalidOperationException($"A reload with one change raised {events} events, expected 2.");
        }

        ReloadOneChange();
        events = 0;
        ReloadUnchanged();
        if (events != 0 || _tokens.Errors.Count != 0)
        {
            throw new InvalidOperationException("A reload with no change raised an event or reported errors.");
        }
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _original.Dispose();
        _changed.Dispose();
    }

    [Benchmark]
    public void ReloadOneChange()
    {
        _flip = !_flip;
        var stream = _flip ? _changed : _original;
        stream.Position = 0;
        _tokens.Reload(0, stream);
    }

    [Benchmark]
    public void ReloadUnchanged()
    {
        var stream = _flip ? _changed : _original;
        stream.Position = 0;
        _tokens.Reload(0, stream);
    }
}
