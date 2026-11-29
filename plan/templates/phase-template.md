# Phase NN: <Title>

> **Status**: Planning

<!-- Status is one of: Planning, In Progress, Partial, Complete, Deferred, Future, On Hold (see ../README.md). Delete this comment. -->

**Goal:** <One sentence: what a consumer can do when this phase lands.>

**Design doc:** <The sections of `design-token-library.md` this phase implements, e.g. "Requirements 1-2; DTCG spec coverage: groups, `$type` inheritance". Owner-approved work the doc does not mention says "beyond design doc; Victor to review"; work that contradicts the doc belongs in the On Hold phase instead.>

**Depends on:** <Phase IDs that must be Complete first, or "none".>

## Scope

<Two to five bullets: what is in. Keep it to what the design doc asks for.>

### Out of scope

<What a reader might expect here but is deliberately left to another phase or is a non-goal, with the phase ID or the reason.>

## Features

### FNN.1 <Feature name>

<One short paragraph: the behavior, and the design-doc section it comes from.>

- [ ] TNN.1.1 Write the failing test(s): <category: round trip / edit before-after / resolution / change events / platforms>, <what they assert>
- [ ] TNN.1.2 <Implementation step>
- [ ] TNN.1.3 <XML doc comments / README / CHANGELOG `[Unreleased]` entry>

### FNN.2 <Feature name>

- [ ] TNN.2.1 Write the failing test(s): <...>
- [ ] TNN.2.2 <...>

## Done when

- <Observable bar, e.g. "every fixture in the round-trip corpus loads and saves byte-identical on net8.0, net10.0 and the net48 netstandard2.0 host">
- Full `dotnet test` green; Native AOT publish smoke test green if the phase touches trimming or platform reach.
- `CHANGELOG.md` `[Unreleased]`, public XML doc comments and `project_facts.md` / `project_decisions.md` updated where this phase changed them.

## Decisions

<Choices settled while planning or building this phase that only matter to this phase. A decision that outlives the phase goes in `project_decisions.md` instead. Format: "Chose X, not Y, because Z.">

## Open questions

- [ ] <Question for the owner, with a recommendation.>
