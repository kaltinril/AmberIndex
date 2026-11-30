#!/usr/bin/env bash
# Fails when a Native AOT publish log holds a trim (IL2xxx) or AOT (IL3xxx) warning that is not listed in
# aot-known-warnings.txt (F04.9). Every warning, known or not, is printed; nothing is hidden from the log.
#
# Usage: apps/aot-warning-gate.sh <publish.log> [known-warnings file]
# Writes a Markdown report to $GITHUB_STEP_SUMMARY when it is set (GitHub Actions).
set -euo pipefail
export LC_ALL=C

log="${1:?usage: aot-warning-gate.sh <publish.log> [known-warnings file]}"
known="${2:-$(dirname "$0")/aot-known-warnings.txt}"
summary="${GITHUB_STEP_SUMMARY:-/dev/null}"

# One key per distinct warning: "<code> <origin>". The origin is what the AOT compiler names before the first
# ": " (a member such as "CsvHelper.ObjectCreator.CreateInstanceFunc(Type,Type[])"); a compiler analyzer line
# has no member, so its whole message is the key and it never matches a known entry. MSBuild repeats each
# warning with a " [project]" suffix, which is dropped before the duplicates are removed. A warning MSBuild
# promoted to an error ("error IL2026: ...") counts the same way.
found=$(tr -d '\r' < "$log" \
  | grep -oE '(warning|error) IL[23][0-9]{3}: .*' \
  | sed -E -e 's/ \[[^]]*\]$//' -e 's/^(warning|error) //' \
  | awk '{ code = substr($0, 1, 6); msg = substr($0, 9); i = index(msg, ": "); if (i > 0) msg = substr(msg, 1, i - 1); print code " " msg }' \
  | sort -u || true)

expected=$(tr -d '\r' < "$known" | grep -vE '^[[:space:]]*(#|$)' | sort -u || true)

unknown=$(comm -23 <(printf '%s\n' "$found" | sed '/^$/d') <(printf '%s\n' "$expected" | sed '/^$/d'))
matched=$(comm -12 <(printf '%s\n' "$found" | sed '/^$/d') <(printf '%s\n' "$expected" | sed '/^$/d'))
stale=$(comm -13 <(printf '%s\n' "$found" | sed '/^$/d') <(printf '%s\n' "$expected" | sed '/^$/d'))

count() { if [ -z "$1" ]; then echo 0; else printf '%s\n' "$1" | wc -l | tr -d ' '; fi; }

{
  echo "### Native AOT trim and AOT warnings"
  echo ""
  echo "New (fail the gate): $(count "$unknown"). Known upstream (aot-known-warnings.txt): $(count "$matched")."
  if [ -n "$unknown" ]; then
    echo ""
    echo "New warnings:"
    echo '```'
    printf '%s\n' "$unknown"
    echo '```'
  fi
  if [ -n "$matched" ]; then
    echo ""
    echo "Known upstream warnings, still present (see upstream_outstanding_issues.md):"
    echo '```'
    printf '%s\n' "$matched"
    echo '```'
  fi
  if [ -n "$stale" ]; then
    echo ""
    echo "Known entries no longer reported (delete them, and their upstream entry once the fix is picked up):"
    echo '```'
    printf '%s\n' "$stale"
    echo '```'
  fi
} | tee -a "$summary"

if [ -n "$unknown" ]; then
  echo "::error::$(count "$unknown") trim or AOT warning(s) not in aot-known-warnings.txt; fix them (F04.9)."
  exit 1
fi
