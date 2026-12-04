using AmberIndex.Editor.ValueEditors;
using Shouldly;
using Xunit;

namespace AmberIndex.Editor.Tests.ValueEditors;

/// <summary>The number fields' tiny arithmetic: invariant numbers, + - * / and parentheses, and nothing else.</summary>
public sealed class NumberExpressionTests
{
    [Theory]
    [InlineData("12", 12)]
    [InlineData("12*2", 24)]
    [InlineData("16+4", 20)]
    [InlineData("10/4", 2.5)]
    [InlineData("2+3*4", 14)]
    [InlineData("(2+3)*4", 20)]
    [InlineData("-5", -5)]
    [InlineData("-(2+3)", -5)]
    [InlineData("+7", 7)]
    [InlineData(" 3 - 1 ", 2)]
    [InlineData(".5", 0.5)]
    [InlineData("1.5e2", 150)]
    [InlineData("2E-1", 0.2)]
    [InlineData("8-2-1", 5)]
    [InlineData("16/4/2", 2)]
    [InlineData("0.1+0.2", 0.30000000000000004)]
    public void A_valid_expression_evaluates_left_to_right_with_the_usual_precedence(string text, double expected)
    {
        NumberExpression.TryEvaluate(text, out var value, out var error).ShouldBeTrue(error);
        value.ShouldBe(expected);
        error.ShouldBeNull();
    }

    [Theory]
    [InlineData("", "Type a number")]
    [InlineData("   ", "Type a number")]
    [InlineData("12*", "Not a number")]
    [InlineData("abc", "Not a number")]
    [InlineData("1,5", "Not a number")]
    [InlineData("(2+3", "Not a number")]
    [InlineData("2+3)", "Not a number")]
    [InlineData("1..2", "Not a number")]
    [InlineData("1e", "Not a number")]
    [InlineData("1/0", "too large")]
    [InlineData("1e400", "too large")]
    public void An_invalid_expression_is_refused_with_a_message(string text, string message)
    {
        NumberExpression.TryEvaluate(text, out _, out var error).ShouldBeFalse();
        error.ShouldNotBeNull().ShouldContain(message, Case.Sensitive);
    }

    [Fact]
    public void Deep_nesting_is_refused_instead_of_overflowing_the_stack()
    {
        var text = new string('(', 100_000) + "1" + new string(')', 100_000);

        NumberExpression.TryEvaluate(text, out _, out var error).ShouldBeFalse();
        error.ShouldNotBeNull().ShouldContain("Not a number", Case.Sensitive);
    }

    [Fact]
    public void Moderate_nesting_still_evaluates()
    {
        var text = new string('(', 32) + "6*7" + new string(')', 32);

        NumberExpression.TryEvaluate(text, out var value, out _).ShouldBeTrue();
        value.ShouldBe(42);
    }
}
