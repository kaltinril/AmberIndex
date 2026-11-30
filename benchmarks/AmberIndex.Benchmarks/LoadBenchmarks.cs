using System;
using System.IO;
using System.Text;
using System.Text.Json;
using AmberIndex.Benchmarks.Support;
using BenchmarkDotNet.Attributes;
#if NETFRAMEWORK
using System.Reflection;
using System.Runtime.Versioning;
#endif

namespace AmberIndex.Benchmarks;

/// <summary>The file a <see cref="LoadBenchmarks"/> run loads.</summary>
public enum LoadInput
{
    /// <summary>The synthetic file with 100 tokens.</summary>
    Tokens100,

    /// <summary>The synthetic file with 5,000 tokens.</summary>
    Tokens5000,

    /// <summary>The synthetic file with 50,000 tokens.</summary>
    Tokens50000,

    /// <summary>The 5,000-token synthetic file with a comment and a trailing comma per ten tokens.</summary>
    Trivia5000,

    /// <summary>The GitHub Primer fixture (about 165 KB), a real-world file.</summary>
    Primer,
}

/// <summary>
/// <see cref="TokenDocument.Load(ReadOnlySpan{byte}, TokenLoadOptions)"/> and its stream and string overloads,
/// lenient and Strict, over synthetic files of 100, 5,000 and 50,000 tokens (<see cref="SyntheticTokenFile"/>), a
/// commented variant and the Primer fixture. The baseline is a plain <see cref="JsonDocument"/> parse of the same
/// bytes with the same comment and trailing-comma leniency, the floor AmberIndex's load is compared with.
/// Resolution is not on main yet, so this measures load only.
/// </summary>
[MemoryDiagnoser]
public class LoadBenchmarks
{
    private static readonly JsonDocumentOptions LenientJson = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private static readonly TokenLoadOptions Lenient = new();
    private static readonly TokenLoadOptions Strict = new() { Strict = true };

    private byte[] _bytes = [];
    private string _text = string.Empty;
    private MemoryStream _stream = new();

    [ParamsAllValues]
    public LoadInput Input { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        RequireNetStandardAssets();

        int expectedStrictErrors;
        switch (Input)
        {
            case LoadInput.Tokens100:
            case LoadInput.Tokens5000:
            case LoadInput.Tokens50000:
                var tokenCount = Input switch { LoadInput.Tokens100 => 100, LoadInput.Tokens5000 => 5_000, _ => 50_000 };
                SyntheticTokenFile.SelfCheck(tokenCount);
                _bytes = SyntheticTokenFile.Generate(tokenCount);
                expectedStrictErrors = 0;
                break;
            case LoadInput.Trivia5000:
                SyntheticTokenFile.SelfCheck(5_000);
                _bytes = SyntheticTokenFile.Generate(5_000, trivia: true);
                expectedStrictErrors = SyntheticTokenFile.TriviaViolationCount(5_000);
                break;
            default:
                _bytes = EmbeddedFixture.ReadBytes(EmbeddedFixture.Primer);
                expectedStrictErrors = 0;
                break;
        }

        _text = Encoding.UTF8.GetString(_bytes);
        _stream = new MemoryStream(_bytes, writable: false);

        // A run that measured the error path, or an entry point that kept different bytes, would mean nothing.
        Require(LoadSpan(), 0, "span, lenient");
        Require(LoadStream(), 0, "stream, lenient");
        Require(LoadString(), 0, "string, lenient");
        Require(LoadSpanStrict(), expectedStrictErrors, "span, Strict");
    }

    [GlobalCleanup]
    public void Cleanup() => _stream.Dispose();

    [Benchmark(Baseline = true)]
    public JsonValueKind JsonDocumentParse()
    {
        using var document = JsonDocument.Parse(_bytes, LenientJson);
        return document.RootElement.ValueKind;
    }

    [Benchmark]
    public TokenDocument LoadSpan() => TokenDocument.Load(_bytes.AsSpan(), Lenient);

    [Benchmark]
    public TokenDocument LoadSpanStrict() => TokenDocument.Load(_bytes.AsSpan(), Strict);

    [Benchmark]
    public TokenDocument LoadStream()
    {
        _stream.Position = 0;
        return TokenDocument.Load(_stream, Lenient);
    }

    [Benchmark]
    public TokenDocument LoadStreamStrict()
    {
        _stream.Position = 0;
        return TokenDocument.Load(_stream, Strict);
    }

    [Benchmark]
    public TokenDocument LoadString() => TokenDocument.Load(_text, Lenient);

    [Benchmark]
    public TokenDocument LoadStringStrict() => TokenDocument.Load(_text, Strict);

    private void Require(TokenDocument document, int expectedErrors, string entryPoint)
    {
        if (document.Errors.Count != expectedErrors)
        {
            var first = document.Errors.Count > 0 ? $" First: {document.Errors[0].Message}" : string.Empty;
            throw new InvalidOperationException($"{Input} ({entryPoint}) loaded with {document.Errors.Count} errors, expected {expectedErrors}.{first}");
        }

        if (!document.Source.Span.SequenceEqual(_bytes))
        {
            throw new InvalidOperationException($"{Input} ({entryPoint}) did not keep the input bytes.");
        }
    }

    // On net48 these numbers stand for the netstandard2.0 assets Unity runs. The csproj swaps them in
    // (AmberIndexUseNetStandardAssets); this fails the run if a build ever loads another asset, including the
    // runner BenchmarkDotNet generates. Keep the list in sync with AmberIndexNetStandardAssetPackage there.
    private static void RequireNetStandardAssets()
    {
#if NETFRAMEWORK
        const string NetStandard20 = ".NETStandard,Version=v2.0";
        var core = typeof(TokenDocument).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
        if (core != NetStandard20)
        {
            throw new InvalidOperationException($"AmberIndex is the {core ?? "unknown"} build, not {NetStandard20}.");
        }

        // A netstandard2.0 build references netstandard.dll and a .NET Framework build references mscorlib
        // (System.Runtime.CompilerServices.Unsafe, written in IL, has no TargetFrameworkAttribute).
        Type[] swapped =
        [
            typeof(Utf8JsonReader),
            typeof(System.Text.Encodings.Web.JavaScriptEncoder),
            typeof(System.IO.Pipelines.PipeReader),
            typeof(IAsyncDisposable),
            typeof(Span<byte>),
            typeof(System.Numerics.Vector<float>),
            typeof(System.Runtime.CompilerServices.Unsafe),
            typeof(System.Threading.Tasks.ValueTask),
        ];
        foreach (var type in swapped)
        {
            var references = Array.ConvertAll(type.Assembly.GetReferencedAssemblies(), reference => reference.Name);
            if (Array.IndexOf(references, "netstandard") < 0 || Array.IndexOf(references, "mscorlib") >= 0)
            {
                throw new InvalidOperationException($"{type.Assembly.GetName().Name} is not the netstandard2.0 build; see AmberIndexUseNetStandardAssets.");
            }
        }
#endif
    }
}
