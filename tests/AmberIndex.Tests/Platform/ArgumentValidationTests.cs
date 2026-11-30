using System;
using Shouldly;
using Xunit;

namespace AmberIndex.Tests.Platform;

/// <summary>
/// The argument-check call sites read the same on every target: net10.0 binds them to the BCL, the
/// netstandard2.0 core (seen here through InternalsVisibleTo on net48) to its T01.4.4 polyfills. The same
/// assertions on both hosts prove the polyfills throw what the BCL throws.
/// </summary>
public sealed class ArgumentValidationTests
{
    [Fact]
    public void ThrowIfNull_throws_ArgumentNullException_naming_the_argument_expression()
    {
        object? source = null;

        var ex = Should.Throw<ArgumentNullException>(() => ArgumentNullException.ThrowIfNull(source));

        ex.ParamName.ShouldBe("source");
    }

    [Fact]
    public void ThrowIfNull_returns_for_a_non_null_argument()
    {
        object? source = new();

        Should.NotThrow(() => ArgumentNullException.ThrowIfNull(source));
    }

    [Fact]
    public void ThrowIfNullOrEmpty_throws_ArgumentNullException_for_null()
    {
        string? path = null;

        var ex = Should.Throw<ArgumentNullException>(() => ArgumentException.ThrowIfNullOrEmpty(path));

        ex.ParamName.ShouldBe("path");
    }

    [Fact]
    public void ThrowIfNullOrEmpty_throws_ArgumentException_for_empty()
    {
        var path = string.Empty;

        var ex = Should.Throw<ArgumentException>(() => ArgumentException.ThrowIfNullOrEmpty(path));

        ex.ShouldNotBeOfType<ArgumentNullException>();
        ex.ParamName.ShouldBe("path");
    }

    [Fact]
    public void ThrowIfNullOrEmpty_returns_for_a_non_empty_string()
    {
        Should.NotThrow(() => ArgumentException.ThrowIfNullOrEmpty("Boss.Eye.Spread"));
    }
}
