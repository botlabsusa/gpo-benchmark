#!/usr/bin/env bash
# Saved verification check for GPO Benchmark (see verification/SKILL.md).
# Builds the CLI for the local OS (framework-dependent, no Windows needed), scores Microsoft SCT
# baseline data, and asserts: stock==100, weakened copy drops, reports carry no personal paths.
# Usage: scripts/verify/verify-gpo-benchmark.sh [EVIDENCE_DIR]   Exit 0 = PASS, 1 = FAIL, 2 = cannot build/run.
set -uo pipefail
REPO="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
[ -x "$HOME/.dotnet/dotnet" ] && export PATH="$HOME/.dotnet:$PATH"
command -v dotnet >/dev/null || { echo "UNREACHABLE: dotnet 8 SDK not found"; exit 2; }
command -v python3 >/dev/null || { echo "UNREACHABLE: python3 not found"; exit 2; }
EV="${1:-/tmp/verify-gpo-benchmark/$(date +%Y%m%d-%H%M%S)}"
BIN="$EV/cli"; mkdir -p "$EV"
echo "== evidence dir: $EV"
echo "== build CLI (linux-x64, framework-dependent; scoring/report code identical to the Windows EXE)"
if ! dotnet build "$REPO/src/GpoBenchmark.Cli/GpoBenchmark.Cli.csproj" -c Release -r linux-x64 --self-contained false \
      -p:EnableWindowsTargeting=true -o "$BIN" >"$EV/build.log" 2>&1; then
  tail -20 "$EV/build.log"; echo "UNREACHABLE: build failed (log: $EV/build.log)"; exit 2
fi
echo "== run assertions"
python3 "$REPO/scripts/verify/verify_gpo_benchmark.py" "$BIN/gpo-benchmark.dll" "$EV/work" 2>&1 | tee "$EV/run.log"
rc=${PIPESTATUS[0]}
[ "$rc" -eq 0 ] && echo "RESULT: PASS" || echo "RESULT: FAIL (exit $rc) -- see $EV/run.log and $EV/work/result.json"
exit "$rc"
