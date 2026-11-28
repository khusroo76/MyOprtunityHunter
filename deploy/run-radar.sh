#!/bin/zsh
# Unattended Problem Radar run, used by the daily launchd agent.
#
# The three piped answers are menu choices:
#   1) module   -> Problem Radar
#   1) industry -> first entry of "Industries" in appsettings.json
#   1) region   -> first entry of "Regions" in appsettings.json
# Change the answers (or reorder the lists) to change what runs every day.
#
# Environment. launchd does not pass your shell through, so change the defaults here for the scheduled job:
#   OH_ATTEMPTS    how many times to retry an empty or failed radar run (default 2)
#   OH_RETRY_DELAY seconds to wait between attempts (default 60)
set -u

HERE="$(cd "$(dirname "$0")" && pwd)"
cd "$HERE" || exit 1

mkdir -p "$HERE/output" "$HERE/logs"

attempts="${OH_ATTEMPTS:-2}"
delay="${OH_RETRY_DELAY:-60}"

rc=1
attempt=1
while [ "$attempt" -le "$attempts" ]; do
  printf '1\n1\n1\n' | "$HERE/app/OpportunityHunter"
  rc=$?
  printf '%s attempt %s/%s exit=%s\n' "$(date '+%Y-%m-%dT%H:%M:%S%z')" "$attempt" "$attempts" "$rc"

  if [ "$rc" -eq 0 ]; then
    break
  fi

  attempt=$((attempt + 1))
  if [ "$attempt" -le "$attempts" ]; then
    printf '%s retrying in %ss\n' "$(date '+%Y-%m-%dT%H:%M:%S%z')" "$delay"
    sleep "$delay"
  fi
done

if [ "$rc" -eq 0 ]; then
  latest="$(ls -t "$HERE"/output/problem_radar_*.md 2>/dev/null | head -1)"
  if [ -n "$latest" ]; then
    printf '%s wrote %s\n' "$(date '+%Y-%m-%dT%H:%M:%S%z')" "$latest"
  fi
fi

exit "$rc"
