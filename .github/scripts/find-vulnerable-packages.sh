#!/usr/bin/env bash
# Prints every NuGet package, direct or transitive, that has a known advisory of any
# severity, one line per package and project, sorted. Prints nothing when there are none.
# Exits non-zero only when the check itself fails. Run it after `dotnet restore`.
# Used by the CI and Vulnerability scan workflows.
#
# Usage: find-vulnerable-packages.sh [solution-or-project]   (default: Portfolio.sln)
set -euo pipefail

target="${1:-Portfolio.sln}"
report="$(mktemp)"
trap 'rm -f "$report"' EXIT

# dotnet list exits 0 even when it finds vulnerable packages, so read its JSON output.
dotnet list "$target" package --vulnerable --include-transitive --format json > "$report"

jq -r '
  .projects[]
  | (.path | split("/") | last) as $project
  | .frameworks[]?
  | (.topLevelPackages[]?, .transitivePackages[]?)
  | . as $pkg
  | .vulnerabilities[]?
  | "\($project): \($pkg.id) \($pkg.resolvedVersion) (\(.severity)) \(.advisoryurl)"
' "$report" | sort -u
