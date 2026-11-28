# Running OpportunityHunter once a day on macOS

`deploy/install-macos.sh` publishes the app, installs a wrapper and registers a `launchd` user agent that runs the
**Problem Radar** every day at 08:00 local time.

## What is scheduled — and what is not

| Module | Scheduled? | Why |
| --- | --- | --- |
| `1` Problem Radar | **Yes** | It is fully unattended once it has an industry and a region, so the wrapper answers both prompts with option `1` — the first entry of `Industries` / `Regions` in `appsettings.json` — and the run writes `output/problem_radar_<industry>_<region>_<yyyymmdd>.md`. |
| `2` Hunt an opportunity / proposal | No | It stops at a review prompt and only emails after you type `ok`. Run it by hand. |

The daily job never sends email; it only writes Markdown.

## Install or update

```sh
cd /Users/akmalh/Documents/MyWork/MyAgent_01/MyOprtunityHunter
zsh deploy/install-macos.sh                                # every day at 08:00
RADAR_HOUR=6 RADAR_MINUTE=30 zsh deploy/install-macos.sh    # every day at 06:30
```

Re-running the script is also the update path after `git pull`: it republishes, replaces the wrapper, keeps the
existing `appsettings.json`, and reloads the agent.

## Where things live

| Path | What |
| --- | --- |
| `~/Library/Application Support/OpportunityHunter/app/` | Self-contained `osx-arm64` publish; it needs no .NET runtime installed. |
| `…/OpportunityHunter/appsettings.json` | The live configuration, mode `600`. |
| `…/OpportunityHunter/run-radar.sh` | The wrapper the agent runs. |
| `…/OpportunityHunter/output/` | Daily radar Markdown files. |
| `…/OpportunityHunter/logs/radar.out.log`, `radar.err.log` | One block of lines appended per run. |
| `~/Library/LaunchAgents/com.akmalh.opportunityhunter.radar.plist` | The schedule itself. |
| `~/Documents/MyAgent` | **Symlink** to the runtime folder, so the path you asked for keeps working. |

### Why the real files are not inside `~/Documents`

macOS blocks launchd agents from reading `~/Documents` unless the program has been granted Full Disk Access. An
in-place install there fails immediately with:

```
/bin/zsh: can't open input file: /Users/akmalh/Documents/MyAgent/run-radar.sh
```

and `log show --last 5m --predicate 'eventMessage CONTAINS "deny"'` shows
`System Policy: zsh(…) deny(1) file-read-data /Users/akmalh/Documents/MyAgent/run-radar.sh`.

So the installer keeps the runtime in `~/Library/Application Support/OpportunityHunter`, which is not protected, and
makes `/Users/akmalh/Documents/MyAgent` a symlink to it. `cd ~/Documents/MyAgent`, Finder and your editor all behave
as if the files were there, and the agent stays allowed to read them.

If you would rather keep the files literally in `~/Documents`, grant **Full Disk Access** to `/bin/zsh` in System
Settings → Privacy & Security → Full Disk Access, then install in place:

```sh
RUNTIME_DIR="$HOME/Documents/MyAgent" zsh deploy/install-macos.sh "$HOME/Documents/MyAgent"
```

## Day-to-day commands

```sh
# run it now, exactly the way the schedule does
launchctl kickstart -k gui/$(id -u)/com.akmalh.opportunityhunter.radar

# did the last run work? 0 = file written, 1 = nothing verifiable or a failure
launchctl print gui/$(id -u)/com.akmalh.opportunityhunter.radar | grep -E 'state =|last exit'

# logs
tail -30 ~/Documents/MyAgent/logs/radar.out.log
tail -30 ~/Documents/MyAgent/logs/radar.err.log

# newest reports
ls -lt ~/Documents/MyAgent/output | head -3

# change the time only
RADAR_HOUR=6 zsh deploy/install-macos.sh

# stop it
launchctl bootout gui/$(id -u)/com.akmalh.opportunityhunter.radar
```

## Changing what the daily run researches

`run-radar.sh` answers the three prompts with `1`, `1`, `1`:

| Answer | Prompt | Meaning |
| --- | --- | --- |
| `1` | module | Problem Radar |
| `1` | industry | first entry of `Industries` |
| `1` | region | first entry of `Regions` |

To change the daily topic permanently, either reorder the lists in `~/Documents/MyAgent/appsettings.json` — the first
entry wins — or change the second and third answers in `run-radar.sh`, for example `printf '1\n2\n1\n'` for the second
industry while keeping the first region.

## Retries

A radar run can legitimately come back empty: every problem whose source carries no year or whose data point is
missing is dropped, and the app then exits `1`. The wrapper therefore retries by default:

```
2026-11-28T21:40:19+0530 attempt 1/2 exit=1
2026-11-28T21:40:19+0530 retrying in 60s
2026-11-28T21:40:20+0530 attempt 2/2 exit=0
2026-11-28T21:40:20+0530 wrote /…/output/problem_radar_BFSI_India_20261128.md
```

`OH_ATTEMPTS` (default `2`) and `OH_RETRY_DELAY` (seconds, default `60`) are read by `run-radar.sh`. `launchd` does not
pass your shell environment through, so to change them for the scheduled job edit the defaults at the top of
`~/Library/Application Support/OpportunityHunter/run-radar.sh`, or add an `EnvironmentVariables` dict to the plist and
re-run the installer.

## Timing behaviour

- `StartCalendarInterval` uses **local time** and fires the job once per day.
- If the Mac is asleep or you are logged out at 08:00, `launchd` runs the job at the next opportunity after wake or
  login. It does not skip the day and it does not run twice.
- The agent lives in your `gui` session, so it needs you to be logged in to fire on the exact minute. A scheduled wake
  (`sudo pmset repeat wakeorpoweron MTWRFSU 07:55:00`) is the only way to guarantee that.
- `radar.out.log` is appended forever and grows by roughly a screenful per run. Truncate it occasionally with
  `: > ~/Documents/MyAgent/logs/radar.out.log`.

## Uninstall

```sh
launchctl bootout gui/$(id -u)/com.akmalh.opportunityhunter.radar
rm ~/Library/LaunchAgents/com.akmalh.opportunityhunter.radar.plist
rm -rf ~/Library/Application\ Support/OpportunityHunter
rm ~/Documents/MyAgent          # removes only the symlink
```
