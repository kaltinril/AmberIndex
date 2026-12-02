using System;
using System.Collections.Generic;
using AmberIndex.Tests.Support;
using Shouldly;
using Xunit;
using Xunit.Sdk;

namespace AmberIndex.Tests.Robustness;

/// <summary>
/// The gate itself fails: a mutation run reports an exception from the code under test, a broken property and work
/// over budget, naming the seed, case and input.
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

    private static MutationCase<string> Draw(Mutator mutator)
    {
        const string Source = "{color.accent}";
        var applied = new List<MutationKind>();
        var text = mutator.Mutate(Source, applied);
        return new MutationCase<string>(text, text.Length, Source, applied, MutationHarness.ShowText);
    }
}
