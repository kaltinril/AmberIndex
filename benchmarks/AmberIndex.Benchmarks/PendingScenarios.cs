// Phase 14 scenarios that wait for library code not yet on main. Each becomes a benchmark class (or a method on
// LoadBenchmarks) when its dependency merges; plan/phase-14-benchmarks-performance.md tracks them.
//
// TODO T14.1.1: handle.Value (TokenHandle<float>, steady state; Phase 07).
// TODO T14.1.1: TokenSet.GetSingle(path) on a hit (Phase 07).
// TODO T14.1.1: TokenSet.TryGetSingle(path) on a miss (Phase 07).
// TODO T14.1.1: TokenSet.ApplyPendingChanges() with nothing pending (Phase 07).
// TODO T14.1.1: TokenDocument.Load plus resolve at 100, 5,000 and 50,000 tokens, in LoadBenchmarks (Phase 02).
// TODO T14.1.1: Reload with one changed value, SetValue on a large file, and Save (Phases 03 and 07).
// TODO F14.1: TokenPath parse and equality, once TokenPath is on main.
