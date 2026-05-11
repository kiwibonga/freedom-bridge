# Freedom Bridge — Feature Study & Implementation Roadmap

**Project:** Freedom Bridge Improvements
**Status:** Roadmap Finalized
**Date:** 2026-05-11
**Task:** freedom-bridge-improvements-hh8.3

---

## Source Documents

- `freedom-bridge/README.md` — TODO / Wanted section (6 items)
- `freedom-bridge/SKILL.md` — Full skill documentation, API reference, code patterns
- `freedom-bridge/unity_bridge.py` — Python client implementation (existing)
- `spec/auto-extract-usings.md` — Completed spec for auto-extraction
- `freedom-bridge/Assets/FreedomBridge/Recipes/` — Existing recipe folder (only `00_readme.md`)

---

## Feature 1: Bundle Default Recipes

**Priority:** P1 (High — immediate value, improves skill completeness)
**Complexity:** Low-Medium
**Estimated Effort:** 2-3 days

### Description
Ship three ready-to-use recipe bundles with the skill:

1. **Realtime Debugging Recipe** — Adjust `Time.timeScale`, pause playmode, step frames
2. **UI Interface Recipe** — Traverse `UnityEngine.UI` elements, find interactables, map them for agent-triggered events
3. **Overlay Recipe** — Spawn overlay canvas with UI panel; build cheat menu on the fly with clickable on-screen buttons

### Feasibility Assessment: HIGH
- All three recipes use the existing `/exec` endpoint with Mono.CSharp.Evaluator
- No server-side changes required
- Recipes are self-contained C# snippets + markdown instructions
- Only one recipe (`00_readme.md`) currently exists in `Assets/FreedomBridge/Recipes/`

### Detailed Approach

#### Recipe 1: Realtime Debugging (`01_realtime-debug.md`)
**Snippets needed:**
- `01a_pause-playmode.json` — Toggle `Application.isPlaying`, set `Time.timeScale = 0f`
- `01b_step-frame.json` — Single-frame step via `Time.fixedDeltaTime` manipulation + `EditorApplication.isPaused = true`
- `01c_adjust-timescale.json` — Set `Time.timeScale` to custom value (slow-mo, fast-forward)
- `01d-watch-vars.json` — Observe runtime vars: `Application.timeSinceLevelLoad`, `Time.deltaTime`, `Time.frameCount`

**Code patterns (already available in SKILL.md):**
- `Application.isPlaying` check and toggle
- `Time.timeScale = 0f` pause
- `SceneManager` active scene traversal

#### Recipe 2: UI Interface (`02_ui-interface.md`)
**Snippets needed:**
- `02a-traverse-ui.json` — Walk hierarchy: `FindObjectsOfType<GameObject>()`, check for `Image`, `Button`, `Text`, `Toggle`, `Slider` components
- `02b-interactable-map.json` — Build structured report of all interactable UI elements: name, type, position, interactable state, associated event handlers via reflection
- `02c-trigger-event.json` — Click/focus a UI element by name or index: `GetComponent<Button>().onClick.Invoke()`

**Technical notes:**
- `GameObject.FindObjectsOfType<T>()` requires Unity 2018.2+ (project likely has this)
- For older Unity: Use `UnityEngine.UI` namespace + `RectTransform` traversal
- Need to handle `Canvas` sorting/ordering for depth-based UI layer detection

#### Recipe 3: Overlay (`03_overlay-menu.md`)
**Snippets needed:**
- `03a-create-overlay-canvas.json` — Create `Canvas` with `ScreenSpace - Overlay` rendering mode, add `CanvasScaler`, `GraphicRaycaster`
- `03b-spawn-panel.json` — Create `Panel` with customizable text, background, and position
- `03c-button-menu.json` — Create clickable buttons with on-click handler registrations
- `03d-dynamic-cheat.json` — Template for spawning cheat entries (health, money, etc.) on demand

**Technical notes:**
- Use `GameObject.DontDestroyOnLoad()` for persistent overlay
- Raycaster already present in ScreenSpace-Overlay mode (no extra setup needed)
- Button click handlers: store delegate references for cleanup

### Output Structure
```
Assets/FreedomBridge/Recipes/
  01_realtime-debug.md          (markdown recipe)
  02_ui-interface.md            (markdown recipe)
  03_overlay-menu.md            (markdown recipe)
Assets/FreedomBridge/Snippets/
  01a_pause-playmode.json
  01b_step-frame.json
  01c_adjust-timescale.json
  01d_watch-vars.json
  02a_traverse-ui.json
  02b_interactable-map.json
  02c_trigger-event.json
  03a_create-overlay-canvas.json
  03b_spawn-panel.json
  03c_button-menu.json
  03d_dynamic-cheat.json
```

---

## Feature 2: Fix Port Number Confusion

**Priority:** P2 (Medium — reduces friction)
**Complexity:** Low
**Estimated Effort:** 1-2 days

### Description
Resolve port conflicts when multiple Unity instances run simultaneously. Currently the server uses a fixed port (`FreedomBridgeServer.PORT`, default 23456), and the Python client must be manually reconfigured.

### Feasibility Assessment: HIGH
- Server: Change is in `FreedomBridgeServer.cs` — straightforward
- Client: `UNITY_BRIDGE_PORT` env var already supported in `unity_bridge.py`
- Current pain point: If two Unity editors open on the same machine, port collision is common

### Detailed Approach

#### Server-side (FreedomBridgeServer.cs)
**Option A: PID-based port hashing (recommended)**
```csharp
int port = Environment.GetEnvironmentVariable("UNITY_BRIDGE_PORT") 
    ?? Convert.ToInt32(Environment.GetEnvironmentVariable("FREEDOM_BRIDGE_PORT", "23456"));
// If no env var: hash PID for port selection
if (Environment.GetEnvironmentVariable("UNITY_BRIDGE_PORT") == null 
    && Environment.GetEnvironmentVariable("FREEDOM_BRIDGE_PORT") == null)
{
    int pid = System.Diagnostics.Process.GetCurrentProcess().Id;
    port = 23456 + (pid % 500); // Range: 23456–23955
}
```

**Option B: Dynamic bind with `.port` file**
```csharp
// On startup: try preferred port, fall back to 0 (OS-assigned)
// Write actual port to ~/.freedom-bridge/port.pid
```

**Recommended: Option A** — simpler, deterministic, no filesystem dependency.

#### Client-side (unity_bridge.py)
Enhance `UnityBridge` to auto-discover port:

```python
def __init__(self, port=None, timeout=120):
    # Priority: explicit port > env var > .port file > default
    if port is None:
        port = int(os.environ.get("UNITY_BRIDGE_PORT") or 
                    os.environ.get("FREEDOM_BRIDGE_PORT", "23456"))
    # Optional: check .port file as last resort
    self.base = f"http://127.0.0.1:{port}"
```

#### Status endpoint enhancement
Add `pid` and `port` to the `/status` response:
```json
{
  "status": "ok",
  "version": "1.0",
  "port": 23789,
  "pid": 12345,
  "unity_version": "2022.3.15f1"
}
```

---

## Feature 3: Editor Interaction with Playwright (MCP?)

**Priority:** P4 (Low — experimental, deferred)
**Complexity:** High
**Estimated Effort:** 10-15 days

### Description
Connect Freedom Bridge to browser automation tools (Playwright) for:
- Viewing inspector pane contents
- Debugging editor UIs
- Automated inspector actions (search assets, select game objects)

### Feasibility Assessment: LOW-MODERATE
- **Major risk:** Unity's editor inspector is a native C# UI, not a web view (except in Unity 2021+ where the Inspector may be partially Chromium-based)
- **Existing workaround:** SKILL.md already documents `xdotool`/`wmctrl`/`osascript` for window focus
- Playwright would need a working headless Chromium instance pointing at Unity's internal web inspector (if exposed)
- Alternative: Use screen capture + OCR for inspector inspection

### Detailed Approach

#### Phase 1: Window Management (Low risk)
Use existing SKILL.md patterns to:
- Focus specific Unity editor windows by title pattern
- Capture screenshots of those windows via `Camera.ScreenCapture.CaptureScreenshot()` from the game view
- OCR (using the pi-yolo-skill or Tesseract) to extract text from screenshots

#### Phase 2: Unity Web Inspector (if available)
- Check Unity version for embedded web inspector support
- If available, connect via Playwright's CDP protocol
- Navigate inspector tree structure programmatically

#### Phase 3: MCP Integration (optional)
- If using Claude Desktop or similar agent frameworks, expose a MCP server that wraps Playwright actions
- Define tools: `unity_inspect_element`, `unity_click_element`, `unity_get_tree`

### Recommendation
**Defer** until core features are stable. This is the most experimental item. The `xdotool`/`wmctrl` fallback in SKILL.md is sufficient for basic window management. If Unity adds a proper web-based inspector in future versions, revisit this.

---

## Feature 4: Coroutine Improvements

**Priority:** P2 (Medium — important for debugging)
**Complexity:** Medium
**Estimated Effort:** 5-7 days

### Description
Current `/coroutine` only works in Play Mode. Improve:
1. Editor coroutines that run even when not in Play Mode or when paused
2. Choice of execution context: `Editor`, `Update`, `FixedUpdate`, `LateUpdate`
3. Better scheduling control

### Feasibility Assessment: MODERATE
- Play mode coroutines work via `Mono.CSharp.Evaluator` + `StartCoroutine`
- **Challenge:** Unity has NO built-in `EditorCoroutine` system. Unity's internal tools use `EditorApplication.update` callback + a custom coroutine manager
- Need to implement a lightweight coroutine scheduler for editor context

### Detailed Approach

#### Server-side: New `/coroutine_editor` endpoint
```csharp
// New endpoint handling:
POST /coroutine_editor
{
  "code": "yield return new WaitForSeconds(1f); Debug.Log(\"Editor tick\");",
  "timeoutSeconds": 60
}
```

Implementation:
```csharp
// Minimal EditorCoroutine manager (standalone, no external dependency)
public class EditorCoroutineManager
{
    private class State { public IEnumerator iter; public float nextTime; }
    private static List<State> _coroutines = new();
    
    [InitializeOnLoadMethod]
    static void Init() { EditorApplication.update += Update; }
    
    static void Update()
    {
        foreach (var state in _coroutines.ToList())
        {
            if (EditorApplication.isPaused) continue; // optional: respect pause
            try
            {
                if (!state.iter.MoveNext())
                {
                    _coroutines.Remove(state);
                    continue;
                }
                // Handle yield instructions
                var instruction = state.iter.Current;
                if (instruction is WaitForSeconds wait)
                    state.nextTime = Time.time + wait.waitTime;
                else
                    state.nextTime = Time.time;
            }
            catch (Exception e)
            {
                // Report error back to HTTP client
                LogCoroutineError(state.jobId, e);
                _coroutines.Remove(state);
            }
        }
    }
    
    public static string Start(string code, float timeout)
    {
        // Compile code via Evaluator, get IEnumerator, add to _coroutines
        // Returns jobId for polling
    }
}
```

#### Context scheduling (future enhancement)
Support a `context` field in request:
```json
{
  "code": "...",
  "context": "Update|FixedUpdate|LateUpdate|Editor"
}
```

This requires registering callbacks at different points in the frame loop:
- `EditorApplication.update` → Editor context
- Hook into `MonoBehaviour.FixedUpdate` → fixed update context (via script execution order)
- Same for Update/LateUpdate

#### Client-side (`unity_bridge.py`)
Add new method:
```python
def coroutine_exec_editor(self, code, timeout_seconds=60, poll_interval=0.5):
    """Execute coroutine in editor context (works outside play mode)."""
    return self._coroutine_helper("/coroutine_editor", code, timeout_seconds, poll_interval)
```

### Recommendation
**Medium-high priority.** Editor coroutines would enable powerful debugging workflows (e.g., periodically sample game state, run automated tests during editor sessions). The implementation is self-contained in the server side.

---

## Feature 5: Vision Capabilities

**Priority:** P1 (High — high utility for debugging)
**Complexity:** Medium
**Estimated Effort:** 4-6 days

### Description
Add HTTP endpoints for visual capture:
1. Full screenshot (game view)
2. Editor pane screenshots (scene view, inspector, hierarchy)
3. Arbitrary region screenshots
4. Texture viewer (load texture, return as image data)

### Feasibility Assessment: HIGH
- Unity provides `Camera.ScreenCapture.CaptureScreenshot()` for screenshots
- `Texture2D.ReadPixels()` for region capture
- Asset loading + texture export for texture viewer
- All can be implemented via existing `/exec` or new endpoints

### Detailed Approach

#### Endpoint: `/screenshot`
```csharp
[HttpPost("/screenshot")]
public IActionResult Screenshot([FromBody] ScreenshotRequest req)
{
    var path = $"Temp/screenshot_{DateTime.Now:yyyyMMdd_HHmmssfff}.png";
    
    // If width/height specified, capture specific camera
    if (req.Width > 0 && req.Height > 0)
    {
        var cam = req.CameraName == null
            ? Camera.main
            : GameObject.Find(req.CameraName)?.GetComponent<Camera>();
        if (cam != null)
        {
            var rt = new RenderTexture(req.Width, req.Height, 24);
            cam.targetTexture = rt;
            cam.Render();
            var tex = new Texture2D(req.Width, req.Height, TextureFormat.RGB24, false);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, req.Width, req.Height), 0, 0);
            RenderTexture.active = null;
            cam.targetTexture = null;
            DestroyImmediate(rt);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            DestroyImmediate(tex);
        }
    }
    else
    {
        ScreenCapture.CaptureScreenshot(path);
    }
    
    return Ok(new { path = path, message = "Screenshot saved" });
}
```

#### Endpoint: `/texture`
```csharp
[HttpPost("/texture")]
public IActionResult GetTexture([FromBody] TextureRequest req)
{
    // req.path: asset path or asset GUID
    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(req.path)
        ?? AssetDatabase.LoadAssetAtPath<Texture>(req.path) as Texture2D;
    
    if (tex == null) return NotFound();
    
    // Convert to PNG
    var rt = RenderTexture.GetTemporary(tex.width, tex.height);
    Graphics.CopyTexture(tex, rt);
    RenderTexture.active = rt;
    var png = new Texture2D(tex.width, tex.height, TextureFormat.RGB24, false);
    png.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
    png.Apply();
    RenderTexture.active = null;
    RenderTexture.ReleaseTemporary(rt);
    
    return Ok(new { data = Convert.ToBase64String(png.EncodeToPNG()) });
}
```

#### Endpoint: `/editor-screenshot`
Capture a specific editor window by name:
```csharp
[HttpPost("/editor-screenshot")]
public IActionResult EditorScreenshot([FromBody] EditorScreenshotRequest req)
{
    // Find editor window by type or name
    // Render its visible area to a RenderTexture
    // Return base64 PNG
}
```

#### Client-side (`unity_bridge.py`)
```python
def screenshot(self, width=None, height=None, path=None) -> dict:
    """Take a screenshot. Returns dict with path or base64 data."""
    payload = {}
    if width: payload["width"] = width
    if height: payload["height"] = height
    if path: payload["camera"] = path
    return self._post("/screenshot", payload)

def get_texture(self, asset_path: str) -> str:
    """Load a texture and return it as base64 PNG."""
    resp = self._post("/texture", {"path": asset_path})
    return resp.get("data")
```

### Output Format Options
- **PNG path** (server writes to temp dir, returns path) — client can then `GET` it or read from filesystem
- **Base64 PNG** (inline in response) — simpler for agent consumption, larger payloads
- **Recommendation**: Default to base64 for PNGs under 1MB, path-based for larger screenshots

### Recommendation
**High priority.** Visual debugging significantly enhances the agent's ability to understand game state without manual screenshots. The implementation is straightforward using Unity's built-in screenshot/render APIs.

---

## Feature 6: Learn Mode

**Priority:** P3 (Low-Medium — quick documentation win)
**Complexity:** Low
**Estimated Effort:** 1-2 days

### Description
Provide structured guidance for agents and users on creating their own recipes. A "learn mode" that teaches the recipe-writing conventions and patterns.

### Feasibility Assessment: HIGH
- Primarily documentation work — no server changes needed
- Can be implemented as enhanced markdown files in Recipes/ folder
- Could add a `/learn` endpoint (optional) that returns the documentation as JSON

### Detailed Approach

#### Documentation files to create:
```
Assets/FreedomBridge/Recipes/
  00_recipe-template.md      — Template with required sections
  99_learn.md                — Complete guide for recipe creation
  98_cheat-sheet.md          — Quick reference for common patterns
```

#### `00_recipe-template.md` structure:
```markdown
# [Recipe Name]

## Purpose
[One-line description]

## Prerequisites
- [Required endpoints, Unity version notes]

## Usage
- [curl commands or python client calls]

## Snippets
- `snippet-name.json` — [description]

## Tips
- [Common pitfalls, performance notes]
```

#### `99_learn.md` structure:
```markdown
# Learning Freedom Bridge Recipes

## How Recipes Work
[Explanation of the recipe ecosystem]

## Anatomy of a Recipe
[Template walkthrough]

## Anatomy of a Snippet
[JSON format explanation]

## Common Patterns
- Executing code in play mode vs editor mode
- Using coroutines for multi-frame operations
- Error handling and log inspection
- Assembly references and namespace imports

## Debugging Your Recipes
- [How to test a snippet]
- [Reading compile errors]
- [Domain reload gotchas]

## Examples
- [Link to existing recipes]
- [Link to new recipes]

## Contributing
- [How to add new recipes to the skill]
```

#### Optional: `/learn` endpoint (server-side)
```csharp
[HttpGet("/learn")]
public IActionResult Learn()
{
    var docs = new Dictionary<string, string>();
    foreach (var file in Directory.GetFiles("Assets/FreedomBridge/Recipes/", "9*.md"))
        docs[Path.GetFileName(file)] = File.ReadAllText(file);
    return Ok(docs);
}
```

### Client-side enhancement:
```python
def learn(self) -> dict:
    """Fetch learn-mode documentation from the server."""
    return self._get("/learn")
```

### Recommendation
**Quick win.** Implement as documentation first. Add `/learn` endpoint only if agent consumption of the docs is a bottleneck. This is the fastest feature to implement.

---

## Summary Matrix

| # | Feature | Priority | Complexity | Effort | Feasibility | Status |
|---|---------|----------|------------|--------|-------------|--------|
| 6 | **Learn mode** | P3 | Low | 1-2 days | High | ✅ Can be done now |
| 2 | **Fix port confusion** | P2 | Low | 1-2 days | High | ✅ Can be done now |
| 1 | **Bundle default recipes** | P1 | Low-Med | 2-3 days | High | ✅ Can be done now |
| 5 | **Vision capabilities** | P1 | Medium | 4-6 days | High | ✅ Should be done now |
| 4 | **Coroutine improvements** | P2 | Medium | 5-7 days | Moderate | ⏳ Medium term |
| 3 | **Playwright/MCP** | P4 | High | 10-15 days | Low-Mod | ❌ Defer |

## Recommended Implementation Order

```
Phase 1 (Quick wins, Week 1):
  1. Learn mode (documentation) ── 1-2 days
  2. Fix port confusion ─────────── 1-2 days
  3. Bundle default recipes ─────── 2-3 days

Phase 2 (Core features, Week 2-3):
  4. Vision capabilities ────────── 4-6 days
  5. Coroutine improvements ─────── 5-7 days

Phase 3 (Deferred):
  6. Playwright/MCP ─────────────── 10-15 days (experimental)
```

## Risk Assessment

| Risk | Likelihood | Impact | Mitigation |
|------|-----------|--------|------------|
| Port collision with multi-instance | High | Medium | PID-based port resolution |
| Coroutine scheduler bugs | Medium | High | Extensive unit testing, graceful error reporting |
| Screenshot performance overhead | Low | Low | Async capture, base64 compression |
| Unity version compatibility | Medium | Medium | Version checks in server, graceful fallbacks |
| Playwright integration fails | High | High | Defer to Phase 3, use OCR fallback |

## Open Questions

1. **Screenshot base64 vs file path:** Should `/screenshot` return inline base64 or a file path? Base64 is simpler for agents but increases payload size.
2. **Port range size:** Should the PID-based hash cover 500 ports (23456-23955) or 1000? 500 should be sufficient for 99.9% of use cases.
3. **Editor coroutine pause behavior:** Should editor coroutines respect `EditorApplication.isPaused`? Pausing may break timing expectations.
4. **Texture viewer format:** Should `/texture` support JPEG (smaller) or PNG (lossless)? Default to PNG.
5. **Learn mode endpoint:** Should `/learn` be a permanent API endpoint or just documentation in Recipes/? 

---

## Dependencies Between Features

```
Learn mode (6) ──→ Bundled recipes (1)    — Learn docs describe recipe format
Port fix (2) ────→ All features             — Any server change benefits from port fix
Vision (5) ──────→ Coroutine improvements (4) — Screenshot polling benefits from async coroutines
Playwright (3) ──→ Vision (5)              — Could use Vision for screenshot analysis
```

---

## Conclusion

The Freedom Bridge project has a clear implementation path. Features 6, 2, and 1 are self-contained low-effort items that can be completed in a single sprint. Features 5 and 4 require more server-side work but are highly impactful. Feature 3 is deferred pending Unity ecosystem stability for browser automation.

**Total estimated effort for Phases 1-2: ~2-3 weeks** of focused development.
