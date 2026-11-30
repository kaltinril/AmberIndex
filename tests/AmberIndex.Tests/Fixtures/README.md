# Fixtures

Byte-exact DTCG token files for the round-trip tests. They are `-text` in `.gitattributes`, so git
never converts their line endings, and they are embedded into the test assembly (every file here
except this README), so tests read them without touching the disk. Write new fixtures as exact
bytes and never "fix" their indentation, line endings or BOM.

Third-party sets live in their own folders (`dtcg-test-suite/`, `terrazzo/`), each with a `README.md` holding
the source, pinned commit, licence and re-vendoring steps. Their upstream lengths and git blob ids are recorded
in `../Support/VendoredFixtures.cs` and checked by `../RoundTrip/VendoredFixtureTests.cs`. A set's licence file
must be its `README.md`: any other file in these folders is embedded and enumerated as a fixture.
