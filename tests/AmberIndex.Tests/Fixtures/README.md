# Fixtures

Byte-exact DTCG token files for the round-trip tests. They are `-text` in `.gitattributes`, so git
never converts their line endings, and they are embedded into the test assembly (every file here
except this README), so tests read them without touching the disk. Write new fixtures as exact
bytes and never "fix" their indentation, line endings or BOM.
