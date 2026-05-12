#!/usr/bin/env python3
"""
Test script for Freedom Bridge auto-extract usings feature.
Tests the /exec endpoint when 'usings' parameter is omitted —
the C# server should auto-detect and inject them.
"""

import json
import sys
import time
import urllib.request
import urllib.error

FB_PORT = 23456
FB_BASE = f"http://127.0.0.1:{FB_PORT}"


def http_post(path, body):
    url = f"{FB_BASE}{path}"
    data = json.dumps(body).encode()
    req = urllib.request.Request(url, data=data, method='POST')
    req.add_header('Content-Type', 'application/json')
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            return json.loads(r.read()), r.getcode()
    except urllib.error.HTTPError as e:
        return json.loads(e.read()), e.code
    except urllib.error.URLError as e:
        print(f"  ERROR: Connection failed — {e.reason}")
        return None, 0


def wait_for_server(timeout=30):
    deadline = time.time() + timeout
    while time.time() < deadline:
        try:
            with urllib.request.urlopen(f"{FB_BASE}/status", timeout=3) as r:
                data = json.loads(r.read())
                print(f"  Freedom Bridge is ready: {data['status']}")
                return True
        except Exception:
            pass
        time.sleep(1)
    print(f"ERROR: Freedom Bridge server not reachable after {timeout}s")
    return False


def test_auto_extract_basic():
    """Code has a using statement, no 'usings' field — server auto-extracts."""
    print("\n[Test 1] POST /exec — code has usings, 'usings' field omitted")
    code = "using System;\nSystem.DateTime.Now.ToString()"
    body = {"code": code}
    resp, _ = http_post("/exec", body)
    if resp is None:
        return False
    success = resp.get("success") is True
    if success:
        print("  ✅ PASS — Auto-extracted using statements and executed successfully")
    else:
        print(f"  ❌ FAIL — {resp.get('error', 'unknown')}")
    return success


def test_auto_extract_multiple():
    """Multiple usings in code, no 'usings' field."""
    print("\n[Test 2] POST /exec — multiple usings, auto-extracted")
    code = "using System;\nusing System.Text;\nnew System.Text.StringBuilder().Append('ok').ToString()"
    body = {"code": code}
    resp, _ = http_post("/exec", body)
    if resp is None:
        return False
    success = resp.get("success") is True
    if success:
        print("  ✅ PASS — Multiple auto-extracted usings executed successfully")
    else:
        print(f"  ❌ FAIL — {resp.get('error', 'unknown')}")
    return success


def test_no_usings_in_code():
    """Code has no usings at all."""
    print("\n[Test 3] POST /exec — code has no using statements")
    code = "1 + 2 + 3"
    body = {"code": code}
    resp, _ = http_post("/exec", body)
    if resp is None:
        return False
    success = resp.get("success") is True
    if success:
        print("  ✅ PASS — Code without usings executed successfully")
    else:
        print(f"  ❌ FAIL — {resp.get('error', 'unknown')}")
    return success


def test_explicit_usings_still_work():
    """Explicit 'usings' parameter still takes precedence."""
    print("\n[Test 4] POST /exec — explicit 'usings' parameter (not auto-extract)")
    code = "System.DateTime.Now.Year.ToString()"
    body = {"code": code, "usings": "using System;"}
    resp, _ = http_post("/exec", body)
    if resp is None:
        return False
    success = resp.get("success") is True
    if success:
        print("  ✅ PASS — Explicit usings parameter still works correctly")
    else:
        print(f"  ❌ FAIL — {resp.get('error', 'unknown')}")
    return success


def test_using_in_comment_ignored():
    """Using in a comment should not be extracted."""
    print("\n[Test 5] POST /exec — using in comment (should be ignored)")
    code = "// using System;\n42"
    body = {"code": code}
    resp, _ = http_post("/exec", body)
    if resp is None:
        return False
    success = resp.get("success") is True
    if success:
        print("  ✅ PASS — Comment usings correctly ignored")
    else:
        print(f"  ❌ FAIL — {resp.get('error', 'unknown')}")
    return success


def test_using_in_string_ignored():
    """Using inside a string literal should not be extracted."""
    print("\n[Test 6] POST /exec — using in string (should be ignored)")
    code = 'var s = "using System;"; s'
    body = {"code": code}
    resp, _ = http_post("/exec", body)
    if resp is None:
        return False
    success = resp.get("success") is True
    if success:
        print("  ✅ PASS — String usings correctly ignored")
    else:
        print(f"  ❌ FAIL — {resp.get('error', 'unknown')}")
    return success


def main():
    print("=" * 60)
    print(" Freedom Bridge Auto-Extract Usings Tests")
    print("=" * 60)

    print(f"\nConnecting to {FB_BASE}...")
    if not wait_for_server():
        sys.exit(1)

    tests = [
        test_auto_extract_basic,
        test_auto_extract_multiple,
        test_no_usings_in_code,
        test_explicit_usings_still_work,
        test_using_in_comment_ignored,
        test_using_in_string_ignored,
    ]

    passed = 0
    for test in tests:
        if test():
            passed += 1

    print(f"\n{'=' * 60}")
    print(f" Results: {passed}/{len(tests)} tests passed")
    print(f"{'=' * 60}")

    sys.exit(0 if passed == len(tests) else 1)


if __name__ == "__main__":
    main()
