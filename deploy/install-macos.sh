#!/bin/zsh
# Installs OpportunityHunter into a target folder and schedules the Problem Radar once a day with launchd.
#
# Usage:
#   deploy/install-macos.sh [visible-path]
#
# visible-path defaults to /Users/akmalh/Documents/MyAgent
#
# macOS blocks launchd agents from reading ~/Documents, ~/Desktop and ~/Downloads unless the program has been
# granted Full Disk Access by hand. So the runtime lives in $RUNTIME_DIR and the visible path becomes a symlink
# to it: the agent stays unrestricted, and the folder you asked for still opens normally.
#
# Environment:
#   RUNTIME_DIR   where app, config, logs and output really live
#                 (default: $HOME/Library/Application Support/OpportunityHunter)
#                 Set RUNTIME_DIR="$PWD" style paths under ~/Documents only if you grant /bin/zsh Full Disk Access.
#   RADAR_HOUR    hour of the daily run, 0-23 (default 8)
#   RADAR_MINUTE  minute of the daily run, 0-59 (default 0)
set -euo pipefail

REPO_DIR="$(cd "$(dirname "$0")/.." && pwd)"
VISIBLE="${1:-/Users/akmalh/Documents/MyAgent}"
RUNTIME="${RUNTIME_DIR:-$HOME/Library/Application Support/OpportunityHunter}"
HOUR="${RADAR_HOUR:-8}"
MINUTE="${RADAR_MINUTE:-0}"
LABEL="com.akmalh.opportunityhunter.radar"
AGENT="$HOME/Library/LaunchAgents/$LABEL.plist"

case "$(uname -m)" in
  arm64) RID="osx-arm64" ;;
  x86_64) RID="osx-x64" ;;
  *) print -u2 "Unsupported architecture: $(uname -m)"; exit 1 ;;
esac

echo "==> Runtime directory: $RUNTIME"
mkdir -p "$RUNTIME/app" "$RUNTIME/logs" "$RUNTIME/output"

echo "==> Publishing a self-contained $RID build"
dotnet publish "$REPO_DIR/OpportunityHunter.csproj" -c Release -r "$RID" --self-contained true -o "$RUNTIME/app"

# The app reads appsettings.json from its working directory (the runtime root), so remove the copies that
# publish dragged along and keep exactly one configuration file.
rm -f "$RUNTIME/app/appsettings.json" "$RUNTIME/app/appsettings.example.json"

echo "==> Installing the wrapper"
install -m 755 "$REPO_DIR/deploy/run-radar.sh" "$RUNTIME/run-radar.sh"

if [ -f "$RUNTIME/appsettings.json" ]; then
  echo "==> Keeping the existing $RUNTIME/appsettings.json"
else
  if [ -f "$REPO_DIR/appsettings.json" ]; then
    cp "$REPO_DIR/appsettings.json" "$RUNTIME/appsettings.json"
  else
    cp "$REPO_DIR/appsettings.example.json" "$RUNTIME/appsettings.json"
  fi
  echo "==> Created $RUNTIME/appsettings.json"
fi
chmod 600 "$RUNTIME/appsettings.json"

echo "==> Linking $VISIBLE -> $RUNTIME"
if [ "$VISIBLE" != "$RUNTIME" ]; then
  if [ -L "$VISIBLE" ]; then
    rm "$VISIBLE"
  elif [ -d "$VISIBLE" ]; then
    rmdir "$VISIBLE" 2>/dev/null || {
      print -u2 "Refusing to replace non-empty $VISIBLE. Move it aside and re-run."
      exit 1
    }
  fi
  ln -s "$RUNTIME" "$VISIBLE"
fi

echo "==> Writing $AGENT"
mkdir -p "$HOME/Library/LaunchAgents"
cat > "$AGENT" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key>
  <string>$LABEL</string>
  <key>ProgramArguments</key>
  <array>
    <string>/bin/zsh</string>
    <string>$RUNTIME/run-radar.sh</string>
  </array>
  <key>WorkingDirectory</key>
  <string>$RUNTIME</string>
  <key>StartCalendarInterval</key>
  <dict>
    <key>Hour</key>
    <integer>$HOUR</integer>
    <key>Minute</key>
    <integer>$MINUTE</integer>
  </dict>
  <key>StandardOutPath</key>
  <string>$RUNTIME/logs/radar.out.log</string>
  <key>StandardErrorPath</key>
  <string>$RUNTIME/logs/radar.err.log</string>
  <key>ProcessType</key>
  <string>Background</string>
  <key>LowPriorityIO</key>
  <true/>
</dict>
</plist>
PLIST

plutil -lint "$AGENT"

launchctl bootout "gui/$(id -u)/$LABEL" 2>/dev/null || true
launchctl bootstrap "gui/$(id -u)" "$AGENT"
launchctl enable "gui/$(id -u)/$LABEL"

echo
printf 'Scheduled: every day at %02d:%02d local time.\n' "$HOUR" "$MINUTE"
echo "Run it now:  launchctl kickstart -k gui/$(id -u)/$LABEL"
echo "Status:      launchctl print gui/$(id -u)/$LABEL | head -20"
echo "Logs:        $VISIBLE/logs/radar.out.log and $VISIBLE/logs/radar.err.log"
echo "Config:      $VISIBLE/appsettings.json (mode 600)"
