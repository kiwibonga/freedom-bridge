# Freedom Bridge — Feature Study & Feasibility Assessment

**Project:** Freedom Bridge Improvements
**Status:** Spec Draft
**Date:** 2026-05-10

---

## Source

Based on README TODO section and SKILL.md analysis.

---

## Feature: Bundle Default Recipes

**Priority:** P2
**Complexity:** Medium
**Estimated Effort:** 3-5 days

### Description
Ship 3 ready-to-use recipe bundles with the skill:

1. **Realtime Debugging Recipe** — Adjust Time.timeScale, pause playmode, step frames
2. **UI Interface Recipe** — Traverse Unity.UI elements, find interactables, map them for agent to trigger events
3. **Overlay Recipe** — Spawn overlay canvas with UI panel, build cheat menu on the fly

### Feasibility
- **High feasibility** — All use existing `/exec` endpoint and Unity APIs
- Debugging: `Time.timeScale = 0f;` + `Application.timeSinceLevelLoad` access
- UI: `UnityEngine.UI` traversal via `GameObject.FindObjectOfType<T>()` and reflection
- Overlay: `Canvas`, `CanvasGroup`, `Button` creation via `/exec`

### Approach
Write each as a markdown recipe + JSON snippet in the existing Recipes/ folder.

---

## Feature: Fix Port Number Confusion

**Priority:** P3
**Complexity:** Low
**Estimated Effort:** 1 day

### Description
Randomize port based on PID to avoid conflicts when multiple Unity instances run simultaneously.

### Feasibility
- **High feasibility** — Simple server-side change
- Current: Fixed `FreedomBridgeServer.PORT` (default 23456)
- Proposed: `BASE_PORT + (PID % 1000)` or read from env `UNITY_BRIDGE_PORT`

### Approach
1. Server: If `PORT` env var is not set, compute port from PID
2. Server: Write port to a `.port` file on startup
3. Client: Read `.port` file as fallback if env var not set

---

## Feature: Editor Interaction with Playwright (MCP?)

**Priority:** P4
**Complexivity:** High
**Estimated Effort:** 10-15 days

### Description
Connect Freedom Bridge to a browser automation tool (Playwright) for:
- Viewing inspector pane
- Debugging editor UIs
- Automated UI interaction

### Feasibility
- **Moderate feasibility** — Requires Playwright setup + Unity window management
- On Linux: `xdotool` or `wmctrl` for window focus (already documented in SKILL.md)
- Playwright would need Unity's internal Chromium-based inspector (Unity 2021+)
- **Risk:** Unity's editor UI may not be easily automated via browser tools

### Approach
1. Experiment with Unity's inspector as a Chromium embedded window
2. If successful, create Playwright scripts for common inspector actions
3. If unsuccessful, fall back to `xdotool`/`wmctrl` for window management + screenshot analysis

### Recommendation
Low priority, experimental. Defer until core features are stable.

---

## Feature: Coroutine Improvements

**Priority:** P2
**Complexity:** Medium
**Estimated Effort:** 5-7 days

### Description
Current `/coroutine` only works in Play Mode. Improve:
- Editor coroutines not affected by play mode or pause
- Choice of execution context: Editor, Update, FixedUpdate, LateUpdate

### Feasibility
- **Moderate feasibility** — Editor coroutines require Unity's `EditorCoroutine` infrastructure (not built-in, needs third-party or custom implementation)
- Play mode coroutines already work via `Mono.CSharp.Evaluator`

### Approach
1. Implement a minimal `EditorCoroutine` manager using Unity's `EditorApplication.update` event
2. Support coroutine scheduling in different contexts
3. Add a new endpoint `/coroutine_editor` or extend `/coroutine` with a `context` field

### Recommendation
Medium-high priority. Useful for debugging workflows.

---

## Feature: Vision Capabilities

**Priority:** P2
**Complexity:** Medium
**Estimated Effort:** 5-7 days

### Description
Pull screenshots through HTTP:
- Full screenshot
- Editor pane screenshots
- Arbitrary region screenshots
- Texture viewer

### Feasibility
- **High feasibility** — Can use Unity's `Camera.ScreenCapture.CaptureScreenshot()` and `Texture2D.ReadPixels()`
- Editor pane screenshots: RenderTexture capture of inspector/scene view
- Texture viewer: Export texture as base64 JPEG

### Approach
1. New endpoint `/screenshot` — captures full game view
2. New endpoint `/texture/{path}` — loads and returns a texture as image data
3. New endpoint `/editor-pane/{name}` — captures specific editor window via RenderTexture

### Recommendation
High priority. Enables visual debugging without manual screenshots.

---

## Feature: Learn Mode

**Priority:** P4
**Complexity:** Low
**Estimated Effort:** 2 days

### Description
The skill should spell out instructions on creating recipes — a "learn mode" that teaches agents how to write their own recipes.

### Feasibility
- **High feasibility** — Primarily documentation work
- Could be a `/learn` endpoint that returns recipe-writing guides
- Or simply enhance the existing Recipes/ folder structure with a `00_recipe-template.md`

### Approach
1. Create `Recipes/00_recipe-template.md` with structure and conventions
2. Create `Recipes/99_learn.md` with step-by-step guide
3. Optionally add a `/learn` endpoint that returns these docs

### Recommendation
Low priority. Quick win for documentation, but not a code feature.

---

## Summary Matrix

| Feature | Priority | Complexity | Effort | Feasibility |
|---------|----------|------------|--------|-------------|
| **Auto-extract usings** | P1 | Low | 1 day | High |
| **Bundle default recipes** | P2 | Medium | 3-5 days | High |
| **Coroutine improvements** | P2 | Medium | 5-7 days | Moderate |
| **Vision capabilities** | P2 | Medium | 5-7 days | High |
| **Fix port confusion** | P3 | Low | 1 day | High |
| **Learn mode** | P4 | Low | 2 days | High |
| **Playwright/MCP** | P4 | High | 10-15 days | Low-Moderate |

## Recommended Implementation Order

1. **Auto-extract usings** (quick win, high impact)
2. **Bundle default recipes** (improves skill completeness)
3. **Vision capabilities** (high utility for debugging)
4. **Coroutine improvements** (enables editor-time debugging)
5. **Fix port confusion** (low effort, reduces support burden)
6. **Learn mode** (documentation, quick finish)
7. **Playwright/MCP** (experimental, long tail)
