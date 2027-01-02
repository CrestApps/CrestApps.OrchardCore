#!/usr/bin/env bash
#
# Reports the causes a night of simulation found, each once.
#
#   report-simulator-failures.sh issues triage/issues.json          opens an issue with the label `simulator`
#   report-simulator-failures.sh advisories triage/private.json     opens a draft security advisory
#
# The key at the end of a title, such as (4f1c0a9b2d), is the cause. A cause with an open issue, or with an advisory
# that isn't closed, isn't reported again. Only the number of reports is written to the log.

set -euo pipefail

kind="$1"
file="$2"
most=20

: "${GITHUB_REPOSITORY:?}"

case "$kind" in
  issues)
    gh api "repos/$GITHUB_REPOSITORY/labels/simulator" > /dev/null 2>&1 ||
      gh api "repos/$GITHUB_REPOSITORY/labels" -f name=simulator -f color=5319e7 -f description='Found by a simulation' > /dev/null
    known=$(gh api --paginate "repos/$GITHUB_REPOSITORY/issues?labels=simulator&state=open&per_page=100" --jq '.[].title')
    ;;
  advisories)
    known=$(gh api --paginate "repos/$GITHUB_REPOSITORY/security-advisories?per_page=100" --jq '.[] | select(.state != "closed" and .state != "published") | .summary')
    ;;
  *)
    echo "Unknown kind of report." >&2
    exit 2
    ;;
esac

opened=0
skipped=0

while IFS= read -r group; do
  key=$(jq -r .Key <<< "$group")

  if grep -qF "($key)" <<< "$known"; then
    skipped=$((skipped + 1))
    continue
  fi

  # Many new causes at once are one broken build. The summary has all of them.
  if [ "$opened" -ge "$most" ]; then
    echo "::warning::More than $most new causes. The rest is in the summary only."
    break
  fi

  if [ "$kind" = issues ]; then
    jq '{title: .Title, body: .Body, labels: ["simulator"]}' <<< "$group" |
      gh api "repos/$GITHUB_REPOSITORY/issues" --input - > /dev/null
  else
    jq '{summary: .Title, description: .Body, severity: "high", vulnerabilities: [{package: {ecosystem: "nuget", name: "CrestApps.OrchardCore.OutboundRules"}}]}' <<< "$group" |
      gh api "repos/$GITHUB_REPOSITORY/security-advisories" --input - > /dev/null
  fi

  opened=$((opened + 1))
done < <(jq -c '.[]' "$file")

echo "$opened new, $skipped known."
