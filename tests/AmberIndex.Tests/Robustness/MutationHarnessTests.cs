using System;
using System.Collections.Generic;
using System.Globalization;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;
using Xunit.Sdk;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// The gate itself fails: a mutation run reports an exception from the code under test, a broken property and work
/// over budget, naming the seed, case and input; and the long-run iteration count is read as documented.
/// </summary>
public sealed class MutationHarnessTests
{
    [Fact]
    public void Run_reports_an_exception_thrown_by_the_code_under_test_with_its_seed_and_input()
    {
        var failure = Should.Throw<FailException>(() => MutationHarness.Run(0x5EED, 200, Draw, text =>
            text.IndexOf('{') >= 0 ? throw new InvalidOperationException("parser crashed") : true));

        failure.Message.ShouldSatisfyAllConditions(
            message => message.ShouldMatch(@"seed 0x[0-9A-F]+ case \d+ \(case seed 0x[0-9A-F]+\)"),
            message => message.ShouldContain("System.InvalidOperationException: parser crashed", Case.Sensitive),
            message => message.ShouldContain("input (", Case.Sensitive),
            message => message.ShouldContain("mutations [", Case.Sensitive));
    }

    [Fact]
    public void Run_reports_a_broken_property()
    {
        var failure = Should.Throw<FailException>(() => MutationHarness.Run(0x5EED, 50, Draw, text =>
        {
            text.Length.ShouldBeLessThan(0, "a property no input meets");
            return true;
        }));

        failure.Message.ShouldStartWith("50 of 50 mutated inputs failed", Case.Sensitive);
    }

#if NET
    [Fact]
    public void Run_reports_a_case_that_allocates_more_than_its_budget()
    {
        var failure = Should.Throw<FailException>(() => MutationHarness.Run(0x5EED, 3, Draw, text =>
        {
            var waste = new byte[MutationHarness.AllocationBudget(text.Length) + 1];
            return waste.Length > 0;
        }));

        failure.Message.ShouldContain(", over the budget of ", Case.Sensitive);
    }

    [Fact]
    public void Run_holds_a_case_with_its_own_allocation_budget_to_that_budget()
    {
        static MutationCase<string> DrawWithBudget(Mutator mutator)
        {
            var drawn = Draw(mutator);
            return new MutationCase<string>(drawn.Input, drawn.Size, "{color.accent}", [], MutationHarness.ShowText, 2 * MutationHarness.AllocationBudget(drawn.Size));
        }

        MutationHarness.Run(0x5EED, 3, DrawWithBudget, text => new byte[MutationHarness.AllocationBudget(text.Length) + 1].Length > 0);
        var failure = Should.Throw<FailException>(() => MutationHarness.Run(0x5EED, 3, DrawWithBudget, text =>
            new byte[(2 * MutationHarness.AllocationBudget(text.Length)) + 1].Length > 0));

        failure.Message.ShouldContain(", over the budget of ", Case.Sensitive);
    }
#endif

    [Fact]
    public void Run_passes_and_counts_accepted_cases_when_every_case_holds()
    {
        var result = MutationHarness.Run(0x5EED, 100, Draw, text => text.Length % 2 == 0);

        result.ShouldSatisfyAllConditions(
            () => result.Cases.ShouldBe(100),
            () => (result.Accepted + result.Rejected).ShouldBe(100),
            () => result.Accepted.ShouldBeGreaterThan(0),
            () => result.Rejected.ShouldBeGreaterThan(0));
    }

    [Fact]
    public void Run_passes_a_case_over_the_time_budget_on_its_first_run_only()
    {
        var calls = 0;
        var clock = new FakeClock(OverBudget(500), UnderBudget);

        var result = MutationHarness.Run(0x5EED, 1, Draw, _ =>
        {
            calls++;
            return true;
        }, clock.Start);

        result.ShouldSatisfyAllConditions(
            () => calls.ShouldBe(2, "the slow case is re-run once"),
            () => result.Accepted.ShouldBe(1, "a re-run does not count the case twice"));
    }

    [Fact]
    public void Run_reports_a_case_over_the_time_budget_on_its_first_run_and_its_re_run_with_both_timings()
    {
        var clock = new FakeClock(OverBudget(500), OverBudget(400));

        var failure = Should.Throw<FailException>(() => MutationHarness.Run(0x5EED, 1, Draw, _ => true, clock.Start));

        failure.Message.ShouldSatisfyAllConditions(
            message => message.ShouldStartWith("1 of 1 mutated inputs failed", Case.Sensitive),
            message => message.ShouldMatch(@"seed 0x[0-9A-F]+ case 0 \(case seed 0x[0-9A-F]+\)"),
            message => message.ShouldContain("input (", Case.Sensitive),
            message => message.ShouldContain(Milliseconds(OverBudget(500)) + " ms", Case.Sensitive),
            message => message.ShouldContain(Milliseconds(OverBudget(400)) + " ms", Case.Sensitive),
            message => message.ShouldContain(Milliseconds(MutationHarness.CaseTimeBudget) + " ms budget", Case.Sensitive));
    }

    [Fact]
    public void Run_reports_a_case_that_throws_without_re_running_it_even_when_it_is_also_over_the_time_budget()
    {
        var calls = 0;
        var clock = new FakeClock(OverBudget(500), OverBudget(400));

        var failure = Should.Throw<FailException>(() => MutationHarness.Run(0x5EED, 1, Draw, _ =>
        {
            calls++;
            throw new InvalidOperationException("parser crashed");
        }, clock.Start));

        failure.Message.ShouldSatisfyAllConditions(
            _ => calls.ShouldBe(1),
            message => message.ShouldContain("System.InvalidOperationException: parser crashed", Case.Sensitive),
            message => message.ShouldNotContain(" ms budget", Case.Sensitive));
    }

    [Fact]
    public void Run_reports_a_case_whose_re_run_throws()
    {
        var calls = 0;
        var clock = new FakeClock(OverBudget(500), UnderBudget);

        var failure = Should.Throw<FailException>(() => MutationHarness.Run(0x5EED, 1, Draw, _ =>
            ++calls == 1 ? true : throw new InvalidOperationException("answered differently"), clock.Start));

        failure.Message.ShouldSatisfyAllConditions(
            message => message.ShouldContain("System.InvalidOperationException: answered differently", Case.Sensitive),
            message => message.ShouldContain(Milliseconds(OverBudget(500)) + " ms", Case.Sensitive));
    }

    [Theory]
    [InlineData(null, 7)]
    [InlineData("", 7)]
    [InlineData("  ", 7)]
    [InlineData("1000000", 250_000)]
    [InlineData("2", 1)]
    public void Cases_per_seed_is_the_normal_count_or_the_long_run_total_split_over_the_seeds(string? variable, int expected)
    {
        MutationHarness.CasesPerSeed(7, variable).ShouldBe(expected);
    }

    [Theory]
    [InlineData("many")]
    [InlineData("-5")]
    [InlineData("0")]
    [InlineData("1e6")]
    public void Cases_per_seed_rejects_a_variable_that_is_not_a_positive_integer(string variable)
    {
        Should.Throw<InvalidOperationException>(() => MutationHarness.CasesPerSeed(7, variable))
            .Message.ShouldContain(MutationHarness.IterationsVariable, Case.Sensitive);
    }

    private static TimeSpan UnderBudget => TimeSpan.FromMilliseconds(1);

    private static TimeSpan OverBudget(int milliseconds) => MutationHarness.CaseTimeBudget + TimeSpan.FromMilliseconds(milliseconds);

    private static string Milliseconds(TimeSpan time) => time.TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture);

    private static MutationCase<string> Draw(Mutator mutator)
    {
        const string Source = "{color.accent}";
        var applied = new List<MutationKind>();
        var text = mutator.Mutate(Source, applied);
        return new MutationCase<string>(text, text.Length, Source, applied, MutationHarness.ShowText);
    }

    /// <summary>A clock whose runs take the given times in turn, so the time budget is tested without real waiting.</summary>
    private sealed class FakeClock(params TimeSpan[] runs)
    {
        private int started;

        public Func<TimeSpan> Start()
        {
            var time = started < runs.Length ? runs[started] : TimeSpan.Zero;
            started++;
            return () => time;
        }
    }
}
