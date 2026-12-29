#!/usr/bin/env bash
# Endet nur dann mit 0, wenn der neueste Lauf von „Prüfung vollständig“ (GitHub Actions) für genau diesen Commit grün ist.
#   bash tools/pruefnachweis.sh <besitzer/repo> <commit>
set -euo pipefail
stand=$(gh api "repos/$1/commits/$2/check-runs?per_page=100&check_name=Pr%C3%BCfung%20vollst%C3%A4ndig" \
  -q '[.check_runs[] | select(.app.slug == "github-actions")] | sort_by(.started_at) | last | if . == null then "nicht gelaufen" else (.conclusion // .status) end')
if [ "$stand" != success ]; then
  echo "::error::Die volle Prüfung ist für $2 nicht grün: $stand. Erst einen Zweig pruefung/… mit diesem Commit pushen." >&2
  exit 1
fi
echo "Volle Prüfung grün für $2."
