#!/usr/bin/env bash
set -euo pipefail

# =============================================================================
# Freedom Bridge Test Harness — run_tests.sh
# Launches Unity headless for Freedom Bridge compilation, then runs the
# full test suite against the harness bridge (localhost:9090).
# Generates test-report.md and exits with code 0 (pass) or 1 (fail).
# =============================================================================

PROJECT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
UNITY_EDITOR="/home/kiwibonga/Unity/Hub/Editor/6000.0.43f1/Editor/Unity"
HARBOR_BASE="http://localhost:9090"
HARBOR_STATUS="${HARBOR_BASE}/api/channels"
LOG_FILE="${PROJECT_DIR}/unity-test-log.txt"
REPORT_FILE="${PROJECT_DIR}/test-report.md"
UNITY_PID=""
MAX_HARNESS_WAIT=30

# Colors
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
NC='\033[0m'

log() { echo -e "${GREEN}[Harness]${NC} $*"; }
warn() { echo -e "${YELLOW}[WARN]${NC} $*"; }
err() { echo -e "${RED}[ERROR]${NC} $*"; }

cleanup() {
    if [[ -n "$UNITY_PID" ]] && kill -0 "$UNITY_PID" 2>/dev/null; then
        warn "Cleaning up Unity process (PID: $UNITY_PID)..."
        kill -TERM "$UNITY_PID" 2>/dev/null || true
        sleep 3
        kill -9 "$UNITY_PID" 2>/dev/null || true
    fi
}

trap cleanup EXIT

echo "=============================================="
echo " Freedom Bridge Test Harness"
echo "=============================================="
echo ""

# Verify Unity exists
if [[ ! -x "$UNITY_EDITOR" ]]; then
    err "Unity editor not found at: $UNITY_EDITOR"
    exit 1
fi
log "Unity editor found: $UNITY_EDITOR"

# Check harness bridge is running
log "Checking harness bridge on $HARBOR_BASE..."
harness_ok=false
for i in $(seq 1 $MAX_HARNESS_WAIT); do
    if curl -sf "${HARBOR_STATUS}" > /dev/null 2>&1; then
        log "Harness bridge is reachable!"
        harness_ok=true
        break
    fi
    sleep 1
done

if [[ "$harness_ok" != "true" ]]; then
    err "Harness bridge on $HARBOR_BASE is not reachable after ${MAX_HARNESS_WAIT}s."
    err "Start the harness server first, then run this script again."
    exit 1
fi

# Step 1: Compile the Unity project (just for compilation check)
# This ensures the C# test runner scripts compile correctly.
log ""
log "Step 1: Compiling Unity project..."
log "Project: $PROJECT_DIR"

# Quick compile check — launch Unity briefly to compile scripts
"${UNITY_EDITOR}" \
    -projectPath "$PROJECT_DIR" \
    -batchmode \
    -nographics \
    -executeMethod TestRunner.RunAll \
    -logFile "${LOG_FILE}" \
    > /dev/null 2>&1 &
UNITY_PID=$!

log "Unity PID: $UNITY_PID"

# Wait a bit for Unity to initialize (it will crash on audio but compilation will succeed)
# We give it 40 seconds max — enough for script compilation to complete
unity_ready=false
for i in $(seq 1 80); do
    if ! kill -0 "$UNITY_PID" 2>/dev/null; then
        # Unity exited (either normally or via crash)
        log "Unity process ended."
        break
    fi
    sleep 0.5
done

# Kill Unity gracefully
if kill -0 "$UNITY_PID" 2>/dev/null; then
    kill -TERM "$UNITY_PID" 2>/dev/null || true
    sleep 2
    kill -9 "$UNITY_PID" 2>/dev/null || true
fi
UNITY_PID=""
wait "$UNITY_PID" 2>/dev/null || true
sleep 2  # Let any port releases settle

# Check for compilation errors
if grep -q "error CS" "${LOG_FILE}" 2>/dev/null; then
    err "Compilation errors found in Unity project:"
    grep "error CS" "${LOG_FILE}" 2>/dev/null | head -5
    log "Check the Unity project scripts and fix any compilation errors."
    exit 1
elif grep -q "Scripts have compiler errors" "${LOG_FILE}" 2>/dev/null; then
    err "Scripts have compiler errors."
    exit 1
else
    log "Unity project compiled successfully (no compilation errors)."
fi

# Step 2: Run the full test suite with Python
log ""
log "Step 2: Running endpoint tests..."
log ""

python3 "${PROJECT_DIR}/test_runner.py"
test_exit_code=$?

echo ""
echo "=============================================="
if [[ $test_exit_code -eq 0 ]]; then
    log "✅ ALL TESTS PASSED"
else
    err "❌ Some tests failed"
fi
echo "=============================================="

exit $test_exit_code
