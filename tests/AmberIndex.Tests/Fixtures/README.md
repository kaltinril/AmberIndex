# Fixtures

Byte-exact DTCG token files for the round-trip tests. They are `-text` in `.gitattributes`, so git
never converts their line endings, and they are embedded into the test assembly (every file here
except this README), so tests read them without touching the disk. Write new fixtures as exact
bytes and never "fix" their indentation, line endings or BOM.

Edit before/after pairs live in `Edits/` as `<name>.before.tokens.json` and `<name>.after.tokens.json`: loading the
first and applying the edit its test names must give the second byte for byte.

Third-party sets live in their own folders (`dtcg-test-suite/`, `terrazzo/`), each with a `README.md` holding
the source, pinned commit, licence and re-vendoring steps. Their upstream lengths and git blob ids are recorded
in `../Support/VendoredFixtures.cs` and checked by `../RoundTrip/VendoredFixtureTests.cs`. A set's licence file
must be its `README.md`: any other file in these folders is embedded and enumerated as a fixture.

`fixtures.sha256` records the SHA-256 of every other fixture (`sha256sum` format; vendored folders are left out) and is
embedded under its own name, not as a fixture. `../RoundTrip/CorpusDriftTests.cs` fails, naming the fixture, if one
changed, disappeared or was added without an entry. After adding a fixture, run `pwsh eng/Update-FixtureManifest.ps1`
from the repository root and commit the manifest with it. Never edit the manifest by hand; the script refuses to record
a changed or removed fixture unless given `-AcceptChanges`, which is only for a change you made on purpose.
