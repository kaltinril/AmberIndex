# /test: Run the AmberIndex test suite

Runs the tests and reports results. Tests run on xUnit v3 in Microsoft.Testing.Platform mode, so projects and solutions are passed with `--project` / `--solution`, and VSTest flags such as `--logger` do not exist.

If the solution does not exist yet, say so instead of running anything.

## Full suite (the bar for any change to the reader, writer, resolver, layers, handles or events)

```bash
dotnet test --solution AmberIndex.slnx --configuration Release
```

## Unit tests only (fast; excludes real file-watcher tests)

```bash
dotnet test --solution AmberIndex.slnx --configuration Release -- --filter-not-trait "Category=Integration"
```

## One test class

```bash
dotnet test --project tests/AmberIndex.Tests/AmberIndex.Tests.csproj -- --filter-class "*RoundTripTests"
```

## With TRX results

```bash
dotnet test --solution AmberIndex.slnx --configuration Release --results-directory testresults -- --report-xunit-trx
```

## After running tests, report

1. Total passed / failed / skipped, per target framework (`net10.0`, and `net48` for the `netstandard2.0` host; say so if `net48` did not run, for example on Linux without Mono)
2. Each failed test's name, its failure message and the file:line of the assertion
3. Any skipped test with its reason (a skip that hides coverage is a defect; say so)
4. Whether `git status` is clean afterwards (a test must never rewrite a tracked file)

## Common failures to diagnose

- **A round-trip test fails only on Windows**: a fixture's line endings were converted. Check `git ls-files --eol tests/` and the `-text` rules in `.gitattributes`; never "fix" the fixture. `CorpusDriftTests` names the fixture whose bytes moved; restore it with `git checkout -- <path>`.
- **A test fails on one target only**: a `netstandard2.0` (`net48` host) vs `net10.0` behavior difference; hand it to the `platform-compat` agent.
- **Flaky watcher test**: look for a sleep or a missing `CancellationToken` timeout; watcher tests must wait on a signal.
