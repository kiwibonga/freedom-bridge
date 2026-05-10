# Using-Statement Auto-Extraction — Specification

**Project:** Freedom Bridge Improvements
**Status:** Spec Draft
**Date:** 2026-05-10

---

## Problem Statement

Since Freedom Bridge v0.2, the `/exec` endpoint requires users to explicitly provide `using` statements in the `usings` field:

```json
{"code": "Debug.Log(\"hello\");", "usings": "using UnityEngine;"}
```

This is because Mono.CSharp.Evaluator no longer injects default namespaces (to avoid conflicts with Unity's modular DLL architecture). However, this creates friction — every query requires the user to know which namespaces are needed.

**Goal:** Parse `using` directives from the provided C# code and auto-inject them into the `usings` field. Users should never need to specify using statements separately.

---

## Approach

### Phase 1: Simple Parser (No External Dependencies)

A regex-based or tokenizer-based parser that scans the `code` string for `using` directives and extracts namespace identifiers.

#### Algorithm
```
Input: C# code string
Output: semicolon-separated "using X.Y.Z;" string

1. Strip string literals and comments from code
2. Match patterns: "using [Identifier][.Identifier]*;"
3. Collect unique namespace identifiers
4. Return as semicolon-separated string
5. Prepend to any existing user-provided usings
```

#### Regex Pattern
```regex
^\s*using\s+([\w\.]+)\s*;
```
(Multiline, applied to each line)

#### Example
```csharp
// Input code:
using UnityEngine;
var x = new GameObject();
AssetDatabase.FindAssets("t:Prefab");

// Extracted usings:
using UnityEngine; using UnityEditor;
```

### Phase 2: Improved Accuracy (AST-lite)

For cases where `using` aliases or nested contexts exist:

```csharp
using U = UnityEngine;  // alias — should NOT be extracted as a using
var x = U.GameObject;   // use alias — no additional using needed
```

This requires tracking:
- `using` aliases (`using X = Y.Z;`) — should extract the full alias target
- `global using` directives — should extract as well
- `using` inside namespaces — should still be extracted

### Phase 3: Fallback Mode

If parsing fails or produces no results:
1. Return empty `usings` string (current behavior)
2. Log a warning that manual usings may be needed
3. Optionally suggest common namespaces based on code keywords

---

## Implementation Location

This should be implemented in the **client layer** — either:
- **Python client** (`unity_bridge.py`): Wrap the `exec()` method to auto-extract usings before sending to `/exec`
- **HTTP client / agent wrapper**: A utility function that preprocesses queries before they reach the `/exec` endpoint

Recommended: **Python client (`unity_bridge.py`)** as the primary implementation, since it's the most commonly used client.

### Proposed Method Signature

```python
def exec(self, code, usings=None, auto_extract=True):
    """Execute code with optional auto-extraction of using statements."""
    if auto_extract:
        extracted = self._extract_usings(code)
        usings = self._merge_usings(usings, extracted)
    return self._post_exec(code, usings)

def _extract_usings(self, code):
    """Parse C# code and extract using directives."""
    # Implementation of Phase 1+ algorithms
    pass

def _merge_usings(self, user_usings, extracted_usings):
    """Merge user-provided and extracted usings, deduplicate."""
    pass
```

---

## Edge Cases

| Case | Behavior |
|------|----------|
| `using X = Y;` (alias) | Extract `Y` as the namespace |
| `global using X.Y;` | Extract `X.Y` |
| `using System;` + `using System.IO;` | Extract both, deduplicate |
| `using UnityEngine;` + user provides `using UnityEngine;` | Deduplicate |
| Empty code | No usings extracted |
| Code with no usings | No usings extracted (return empty) |
| Multi-line string literals containing `using` | Ignore (already stripped in Phase 1) |
| Preprocessor directives `#if UNITY_EDITOR` around usings | Extract inside the conditional |

---

## Feasibility Assessment

| Factor | Rating | Notes |
|--------|--------|-------|
| Complexity | Low | Regex parsing covers 95% of cases |
| Dependencies | None | Pure string parsing, no external libs |
| Performance | High | Negligible CPU time for parsing |
| Reliability | High | Regex is deterministic |
| False positives | Low | `using` pattern is unambiguous in C# |
| False negatives | Medium | Complex cases (global usings, conditional usings) need Phase 2 |

**Overall: High confidence, low effort.** Phase 1 can be implemented in a single day. Phase 2 adds robustness but is not strictly necessary for production use.

---

## Design Decisions

1. **Client-side extraction** (not server-side): Keeps the server minimal and doesn't require Unity to be running for extraction
2. **Opt-in (auto_extract=True)**: Maintains backward compatibility; existing code works unchanged
3. **Deduplication**: Prevents CS0105 warnings from duplicate usings
4. **Comment/string stripping**: Essential to avoid matching `using` in comments or string literals

---

## Testing Strategy

1. Unit tests for `_extract_usings()` with various C# code snippets
2. Integration tests: call `bridge.exec()` with code that has implicit usings and verify success
3. Regression tests: verify existing behavior (explicit usings field) is unchanged

---

## Future Enhancements

1. **Namespace priority list**: Auto-add common namespaces (UnityEngine, UnityEditor, System, System.Linq, System.Collections.Generic) even if not found in code
2. **Smart suggestions**: If code uses `GameObject` but no `using UnityEngine;`, suggest it
3. **Caching**: Cache known namespace→type mappings from a previous full-scan of the project
