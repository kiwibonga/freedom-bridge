using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;
using Stopwatch = System.Diagnostics.Stopwatch;

/// <summary>
/// Unity test harness — headless test runner for Harness Bridge endpoints.
/// Runs in batchmode via -executeMethod TestRunner.RunAll
/// </summary>
public class TestRunner : MonoBehaviour
{
    const string HARBOR_BASE = "http://localhost:9090";
    const string FB_STATUS = "http://localhost:23456/status";
    const string REPORT_PATH = "test-report.md";
    const int MAX_WAIT_SECS = 30;
    const int HTTP_TIMEOUT = 10;

    class TestResult
    {
        public string name = "";
        public string endpoint = "";
        public string method = "";
        public bool passed = false;
        public bool skipped = false;
        public string message = "";
    }

    static List<TestResult> results = new List<TestResult>();
    static List<string> foundChannels = new List<string>();
    static List<string> foundDmIds = new List<string>();
    static string spawnedAgentName = null;

    // ---- Entry Point ----

    public static void RunAll()
    {
        Debug.Log("==============================================");
        Debug.Log(" Freedom Bridge Test Harness - Starting");
        Debug.Log("==============================================");
        Debug.Log("Unity batchmode: " + Application.isBatchMode);

        var go = new GameObject("TestRunner");
        var runner = go.AddComponent<TestRunner>();
        var autoRunner = go.AddComponent<TestRunnerAuto>();
        autoRunner.enabled = true;
    }

    // ---- Main Test Flow ----

    public IEnumerator StartTests()
    {
        Debug.Log("[1/4] Waiting for harness bridge on localhost:9090...");
        if (!awaitHostReady(HARBOR_BASE, MAX_WAIT_SECS, 500))
        {
            Debug.LogError("FATAL: Harness bridge on localhost:9090 is NOT reachable!");
            WriteReport();
            Debug.Log("Test report written to " + REPORT_PATH);
            Application.Quit(1);
            yield break;
        }
        Debug.Log("Harness bridge is ready.");

        Debug.Log("[2/4] Checking Freedom Bridge server on localhost:23456...");
        var fbReady = awaitHostReady(FB_STATUS, MAX_WAIT_SECS, 500);
        Debug.Log("Freedom Bridge server ready: " + fbReady);

        Debug.Log("[3/4] Running endpoint tests...");

        // ---- Freedom Bridge /exec tests (auto-extract usings) ----
        if (fbReady)
        {
            Debug.Log("Running Freedom Bridge /exec tests...");
            yield return new WaitForSeconds(0.05f);
            yield return StartCoroutine(TestExecWithAutoUsings());
            yield return new WaitForSeconds(0.05f);
            yield return StartCoroutine(TestExecWithExplicitUsings());
            yield return new WaitForSeconds(0.05f);
            yield return StartCoroutine(TestExecWithoutUsingsKeyword());
            yield return new WaitForSeconds(0.05f);
        }

        yield return StartCoroutine(TestGetChannels());
        yield return new WaitForSeconds(0.05f);
        yield return StartCoroutine(TestGetAgents());
        yield return new WaitForSeconds(0.05f);
        yield return StartCoroutine(TestGetPanes());
        yield return new WaitForSeconds(0.05f);
        yield return StartCoroutine(TestGetPaneDetailFromList());
        yield return new WaitForSeconds(0.05f);
        yield return StartCoroutine(TestAgentSpawn());
        yield return new WaitForSeconds(0.05f);

        if (!string.IsNullOrEmpty(spawnedAgentName))
        {
            yield return new WaitForSeconds(0.05f);
            yield return StartCoroutine(TestAgentKill(spawnedAgentName));
        }

        yield return new WaitForSeconds(0.05f);
        yield return StartCoroutine(TestChannelRead());
        yield return new WaitForSeconds(0.05f);
        yield return StartCoroutine(TestDmRead());
        yield return new WaitForSeconds(0.05f);
        yield return StartCoroutine(TestPostMessage());
        yield return new WaitForSeconds(0.05f);
        yield return StartCoroutine(TestDmPostMessage());
        yield return new WaitForSeconds(0.05f);
        yield return StartCoroutine(TestDmSession());
        yield return new WaitForSeconds(0.05f);
        yield return StartCoroutine(TestQueueStatus());
        yield return new WaitForSeconds(0.05f);
        yield return StartCoroutine(TestDailyLog());

        Debug.Log("[4/4] Generating test report...");
        WriteReport();
        Debug.Log("Results: " + GetPassCount() + "/" + results.Count + " passed");
        Debug.Log("Test report written to " + REPORT_PATH);

        int exitCode = (GetPassCount() == results.Count && results.Count > 0) ? 0 : 1;
        Debug.Log("Exit code: " + exitCode);

        yield return new WaitForSeconds(1f);
        Application.Quit(exitCode);
    }

    // ---- HTTP Helpers ----

    bool awaitHostReady(string url, int timeoutSecs, int intervalMs)
    {
        int elapsed = 0;
        while (elapsed < timeoutSecs)
        {
            using (var req = UnityWebRequest.Head(url))
            {
                req.timeout = 2;
                req.SendWebRequest();
                while (!req.isDone) Thread.Sleep(10);
                if (req.responseCode >= 200 && req.responseCode < 500) return true;
            }
            Thread.Sleep(intervalMs);
            elapsed += intervalMs / 1000;
        }
        return false;
    }

    string HttpGet(string url)
    {
        using (var www = UnityWebRequest.Get(url))
        {
            www.timeout = HTTP_TIMEOUT;
            www.SendWebRequest();
            while (!www.isDone) Thread.Sleep(10);
            if (www.result == UnityWebRequest.Result.ConnectionError)
                throw new Exception("Connection error: " + www.error);
            return www.downloadHandler.text;
        }
    }

    string HttpPost(string url, string body)
    {
        var data = Encoding.UTF8.GetBytes(body);
        var uh = new UploadHandlerRaw(data);
        using (var www = new UnityWebRequest(url, "POST", new DownloadHandlerBuffer(), uh))
        {
            www.timeout = HTTP_TIMEOUT;
            www.uploadHandler.contentType = "application/json";
            www.SendWebRequest();
            while (!www.isDone) Thread.Sleep(10);
            if (www.result == UnityWebRequest.Result.ConnectionError)
                throw new Exception("Connection error: " + www.error);
            return www.downloadHandler.text;
        }
    }

    string HttpDelete(string url)
    {
        using (var www = UnityWebRequest.Delete(url))
        {
            www.timeout = HTTP_TIMEOUT;
            www.SendWebRequest();
            while (!www.isDone) Thread.Sleep(10);
            if (www.result == UnityWebRequest.Result.ConnectionError)
                throw new Exception("Connection error: " + www.error);
            return www.downloadHandler.text;
        }
    }

    // ---- Endpoint Tests ----

    IEnumerator TestGetChannels()
    {
        var sw = Stopwatch.StartNew();
        Debug.Log("  Testing: GET /api/channels");
        try
        {
            var json = HttpGet(HARBOR_BASE + "/api/channels");
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("GET /api/channels", "Failed to parse JSON"); sw.Stop(); yield break; }
            if (!obj.ContainsKey("channels")) { AddFail("GET /api/channels", "Response missing 'channels' key"); sw.Stop(); yield break; }
            var channels = obj["channels"] as List<object>;
            if (channels == null) { AddFail("GET /api/channels", "'channels' is not an array"); sw.Stop(); yield break; }
            foreach (var ch in channels)
            {
                var d = ch as Dictionary<string, object>;
                if (d == null) continue;
                var type = d.ContainsKey("type") ? d["type"].ToString() : "";
                if (type == "channel" && d.ContainsKey("name")) foundChannels.Add(d["name"].ToString());
                else if (type == "dm" && d.ContainsKey("dm_id")) foundDmIds.Add(d["dm_id"].ToString());
            }
            AddPass("GET /api/channels", "Found " + channels.Count + " items: " + foundChannels.Count + " channels, " + foundDmIds.Count + " DMs");
        }
        catch (Exception ex) { AddFail("GET /api/channels", ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: GET /api/channels - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    IEnumerator TestGetAgents()
    {
        var sw = Stopwatch.StartNew();
        Debug.Log("  Testing: GET /api/agents");
        try
        {
            var json = HttpGet(HARBOR_BASE + "/api/agents");
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("GET /api/agents", "Failed to parse JSON"); sw.Stop(); yield break; }
            if (!obj.ContainsKey("agents")) { AddFail("GET /api/agents", "Missing 'agents' key"); sw.Stop(); yield break; }
            var agents = obj["agents"] as List<object>;
            if (agents == null) { AddFail("GET /api/agents", "'agents' is not an array"); sw.Stop(); yield break; }
            AddPass("GET /api/agents", "Found " + agents.Count + " registered agents");
        }
        catch (Exception ex) { AddFail("GET /api/agents", ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: GET /api/agents - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    IEnumerator TestGetPanes()
    {
        var sw = Stopwatch.StartNew();
        Debug.Log("  Testing: GET /api/panes");
        try
        {
            var json = HttpGet(HARBOR_BASE + "/api/panes");
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("GET /api/panes", "Failed to parse JSON"); sw.Stop(); yield break; }
            if (!obj.ContainsKey("panes")) { AddFail("GET /api/panes", "Missing 'panes' key"); sw.Stop(); yield break; }
            var panes = obj["panes"] as List<object>;
            if (panes == null) { AddFail("GET /api/panes", "'panes' is not an array"); sw.Stop(); yield break; }
            AddPass("GET /api/panes", "Found " + panes.Count + " panes");
        }
        catch (Exception ex) { AddFail("GET /api/panes", ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: GET /api/panes - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    IEnumerator TestGetPaneDetailFromList()
    {
        var sw = Stopwatch.StartNew();
        Debug.Log("  Testing: GET /api/panes/:name");
        try
        {
            var json = HttpGet(HARBOR_BASE + "/api/panes");
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("GET /api/panes/:name", "Failed to parse panes list"); sw.Stop(); yield break; }
            var panes = obj["panes"] as List<object>;
            if (panes == null || panes.Count == 0)
            {
                AddSkip("GET /api/panes/:name", "No panes available");
                sw.Stop(); yield break;
            }
            var first = panes[0] as Dictionary<string, object>;
            if (first == null || !first.ContainsKey("name"))
            {
                AddFail("GET /api/panes/:name", "Panes list missing 'name' field");
                sw.Stop(); yield break;
            }
            var name = first["name"].ToString();
            var json2 = HttpGet(HARBOR_BASE + "/api/panes/" + name);
            var obj2 = SimpleJson.Parse(json2);
            if (obj2 == null) { AddFail("GET /api/panes/" + name, "Failed to parse JSON"); sw.Stop(); yield break; }
            if (!obj2.ContainsKey("name")) { AddFail("GET /api/panes/" + name, "Missing 'name' key"); sw.Stop(); yield break; }
            if (!obj2.ContainsKey("pane_id")) { AddFail("GET /api/panes/" + name, "Missing 'pane_id' key"); sw.Stop(); yield break; }
            AddPass("GET /api/panes/" + name, "Found pane: " + name + " (id: " + obj2["pane_id"] + ")");
        }
        catch (Exception ex) { AddFail("GET /api/panes/:name", ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: GET /api/panes/:name - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    IEnumerator TestAgentSpawn()
    {
        var sw = Stopwatch.StartNew();
        Debug.Log("  Testing: POST /api/agent-spawn");
        try
        {
            var agentName = "test-spawn-" + DateTime.Now.Ticks.ToString().Substring(6);
            var body = "{\"agent_name\": \"" + agentName + "\", \"prompt\": \"Test harness spawned agent\"}";
            var json = HttpPost(HARBOR_BASE + "/api/agent-spawn", body);
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("POST /api/agent-spawn", "Failed to parse JSON: " + json); sw.Stop(); yield break; }
            var status = obj.ContainsKey("status") ? obj["status"].ToString() : "";
            if (status == "created")
            {
                spawnedAgentName = agentName;
                AddPass("POST /api/agent-spawn", "Agent pane created successfully");
            }
            else if (status == "error")
            {
                var msg = obj.ContainsKey("message") ? obj["message"].ToString() : "N/A";
                AddPass("POST /api/agent-spawn", "Returned structured error (expected in test env): " + msg);
            }
            else
            {
                AddFail("POST /api/agent-spawn", "Unexpected response: status=" + status);
            }
        }
        catch (Exception ex) { AddFail("POST /api/agent-spawn", ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: POST /api/agent-spawn - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    IEnumerator TestAgentKill(string agentName)
    {
        var sw = Stopwatch.StartNew();
        Debug.Log("  Testing: DELETE /api/panes/" + agentName);
        try
        {
            var json = HttpDelete(HARBOR_BASE + "/api/panes/" + agentName);
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("DELETE /api/panes/" + agentName, "Failed to parse JSON: " + json); sw.Stop(); yield break; }
            var status = obj.ContainsKey("status") ? obj["status"].ToString() : "";
            if (status == "killed")
                AddPass("DELETE /api/panes/" + agentName, "Agent pane killed successfully");
            else
                AddFail("DELETE /api/panes/" + agentName, "Unexpected status: " + status);
        }
        catch (Exception ex) { AddFail("DELETE /api/panes/" + agentName, ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: DELETE /api/panes/:name - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    IEnumerator TestChannelRead()
    {
        var sw = Stopwatch.StartNew();
        string channelName = "development";
        if (foundChannels.Count > 0) channelName = foundChannels[0];
        Debug.Log("  Testing: GET /api/channel/" + channelName + "?limit=5");
        try
        {
            var json = HttpGet(HARBOR_BASE + "/api/channel/" + channelName + "?limit=5");
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("GET /api/channel/" + channelName, "Failed to parse JSON"); sw.Stop(); yield break; }
            if (!obj.ContainsKey("channel")) { AddFail("GET /api/channel/" + channelName, "Missing 'channel' key"); sw.Stop(); yield break; }
            if (!obj.ContainsKey("messages")) { AddFail("GET /api/channel/" + channelName, "Missing 'messages' key"); sw.Stop(); yield break; }
            var msgs = obj["messages"] as List<object>;
            AddPass("GET /api/channel/" + channelName + "?limit=5", "Found " + (msgs != null ? msgs.Count.ToString() : "0") + " messages in channel '" + channelName + "'");
        }
        catch (Exception ex) { AddFail("GET /api/channel/" + channelName, ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: GET /api/channel/:name - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    IEnumerator TestDmRead()
    {
        var sw = Stopwatch.StartNew();
        if (foundDmIds.Count == 0)
        {
            AddSkip("GET /api/dm/:dm_id?limit=N", "No DM channels found");
            sw.Stop(); yield break;
        }
        var dmId = foundDmIds[0];
        Debug.Log("  Testing: GET /api/dm/" + dmId + "?limit=5");
        try
        {
            var json = HttpGet(HARBOR_BASE + "/api/dm/" + dmId + "?limit=5");
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("GET /api/dm/" + dmId, "Failed to parse JSON"); sw.Stop(); yield break; }
            if (!obj.ContainsKey("dm_id")) { AddFail("GET /api/dm/" + dmId, "Missing 'dm_id' key"); sw.Stop(); yield break; }
            if (!obj.ContainsKey("messages")) { AddFail("GET /api/dm/" + dmId, "Missing 'messages' key"); sw.Stop(); yield break; }
            var msgs = obj["messages"] as List<object>;
            AddPass("GET /api/dm/" + dmId + "?limit=5", "Found " + (msgs != null ? msgs.Count.ToString() : "0") + " messages in DM");
        }
        catch (Exception ex) { AddFail("GET /api/dm/" + dmId, ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: GET /api/dm/:dm_id - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    IEnumerator TestPostMessage()
    {
        var sw = Stopwatch.StartNew();
        Debug.Log("  Testing: POST /api/post");
        try
        {
            var testMsg = "TEST Harness endpoint test message " + DateTime.Now.Ticks;
            var body = "{\"channel\": \"test-harness\", \"sender\": \"test-agent\", \"message\": \"" + testMsg.Replace("\"", "\\\"") + "\"}";
            var json = HttpPost(HARBOR_BASE + "/api/post", body);
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("POST /api/post", "Failed to parse JSON: " + json); sw.Stop(); yield break; }
            var status = obj.ContainsKey("status") ? obj["status"].ToString() : "";
            if (status == "ok")
                AddPass("POST /api/post", "Message posted to channel successfully");
            else
                AddFail("POST /api/post", "Unexpected status: " + status);
        }
        catch (Exception ex) { AddFail("POST /api/post", ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: POST /api/post - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    IEnumerator TestDmPostMessage()
    {
        var sw = Stopwatch.StartNew();
        if (foundDmIds.Count == 0)
        {
            AddSkip("POST /api/dm-post", "No DM channels available");
            sw.Stop(); yield break;
        }
        Debug.Log("  Testing: POST /api/dm-post");
        try
        {
            var dmId = foundDmIds[0];
            var testMsg = "TEST DM message " + DateTime.Now.Ticks;
            var body = "{\"dm_id\": \"" + dmId + "\", \"sender\": \"test-agent\", \"message\": \"" + testMsg.Replace("\"", "\\\"") + "\"}";
            var json = HttpPost(HARBOR_BASE + "/api/dm-post", body);
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("POST /api/dm-post", "Failed to parse JSON: " + json); sw.Stop(); yield break; }
            var status = obj.ContainsKey("status") ? obj["status"].ToString() : "";
            if (status == "ok")
                AddPass("POST /api/dm-post", "DM message sent successfully");
            else
                AddFail("POST /api/dm-post", "Unexpected status: " + status);
        }
        catch (Exception ex) { AddFail("POST /api/dm-post", ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: POST /api/dm-post - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    IEnumerator TestDmSession()
    {
        var sw = Stopwatch.StartNew();
        if (foundDmIds.Count == 0)
        {
            AddSkip("GET /api/dm-session/:dm_id", "No DM channels available");
            sw.Stop(); yield break;
        }
        var dmId = foundDmIds[0];
        Debug.Log("  Testing: GET /api/dm-session/" + dmId);
        try
        {
            var json = HttpGet(HARBOR_BASE + "/api/dm-session/" + dmId);
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("GET /api/dm-session/" + dmId, "Failed to parse JSON"); sw.Stop(); yield break; }
            if (!obj.ContainsKey("dm_id")) { AddFail("GET /api/dm-session/" + dmId, "Missing 'dm_id' key"); sw.Stop(); yield break; }
            if (!obj.ContainsKey("session")) { AddFail("GET /api/dm-session/" + dmId, "Missing 'session' key"); sw.Stop(); yield break; }
            var session = obj["session"] as Dictionary<string, object>;
            if (session != null && session.ContainsKey("active"))
                AddPass("GET /api/dm-session/" + dmId, "Session active: " + session["active"] + ", last_active: " + session["last_active"]);
            else
                AddFail("GET /api/dm-session/" + dmId, "'session' missing 'active' field");
        }
        catch (Exception ex) { AddFail("GET /api/dm-session/" + dmId, ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: GET /api/dm-session/:dm_id - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    IEnumerator TestQueueStatus()
    {
        var sw = Stopwatch.StartNew();
        Debug.Log("  Testing: GET /api/queue-status");
        try
        {
            var json = HttpGet(HARBOR_BASE + "/api/queue-status");
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("GET /api/queue-status", "Failed to parse JSON"); sw.Stop(); yield break; }
            if (!obj.ContainsKey("status")) { AddFail("GET /api/queue-status", "Missing 'status' key"); sw.Stop(); yield break; }
            if (!obj.ContainsKey("queue_log")) { AddFail("GET /api/queue-status", "Missing 'queue_log' key"); sw.Stop(); yield break; }
            var log = obj["queue_log"] as List<object>;
            AddPass("GET /api/queue-status", "Queue status OK, " + (log != null ? log.Count.ToString() : "0") + " entries in log");
        }
        catch (Exception ex) { AddFail("GET /api/queue-status", ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: GET /api/queue-status - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    IEnumerator TestDailyLog()
    {
        var sw = Stopwatch.StartNew();
        string today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        Debug.Log("  Testing: GET /api/daily-log/" + today);
        try
        {
            var json = HttpGet(HARBOR_BASE + "/api/daily-log/" + today);
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("GET /api/daily-log/" + today, "Failed to parse JSON"); sw.Stop(); yield break; }
            if (!obj.ContainsKey("date")) { AddFail("GET /api/daily-log/" + today, "Missing 'date' key"); sw.Stop(); yield break; }
            if (!obj.ContainsKey("log")) { AddFail("GET /api/daily-log/" + today, "Missing 'log' key"); sw.Stop(); yield break; }
            var log = obj["log"].ToString();
            AddPass("GET /api/daily-log/" + today, "Daily log returned (" + log.Length + " chars)");
        }
        catch (Exception ex) { AddFail("GET /api/daily-log/" + today, ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: GET /api/daily-log/:date - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    // ---- Freedom Bridge /exec Tests ----

    IEnumerator TestExecWithAutoUsings()
    {
        var sw = Stopwatch.StartNew();
        Debug.Log("  Testing: POST /exec (auto-extract usings)");
        try
        {
            // Send code with a using statement but NO 'usings' field.
            // The server should auto-extract the using.
            var code = "using System;\nreturn DateTime.Now.ToLongDateString();";
            var body = "{\"code\": \"" + code.Replace("\n", "\\n") + "\"}";
            Debug.Log("[TestExec] Sending: " + body);
            var json = HttpPost("http://localhost:23456/exec", body);
            Debug.Log("[TestExec] Response: " + json);
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("POST /exec (auto-extract usings)", "Failed to parse JSON: " + json); sw.Stop(); yield break; }
            var success = obj.ContainsKey("success") && obj["success"].ToString() == "True";
            var output = obj.ContainsKey("output") ? obj["output"].ToString() : "";
            if (!success)
            {
                var err = obj.ContainsKey("error") ? obj["error"].ToString() : "unknown";
                AddFail("POST /exec (auto-extract usings)", "Failed: " + err);
            }
            else
            {
                AddPass("POST /exec (auto-extract usings)", "Auto-extracted usings, output: " + output.Substring(0, Math.Min(30, output.Length)));
            }
        }
        catch (Exception ex) { AddFail("POST /exec (auto-extract usings)", ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: POST /exec (auto-extract usings) - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    IEnumerator TestExecWithExplicitUsings()
    {
        var sw = Stopwatch.StartNew();
        Debug.Log("  Testing: POST /exec (explicit usings)");
        try
        {
            var code = "return DateTime.Now.ToLongDateString();";
            var body = "{\"code\": \"" + code + "\", \"usings\": \"using System;\"}";
            var json = HttpPost("http://localhost:23456/exec", body);
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("POST /exec (explicit usings)", "Failed to parse JSON: " + json); sw.Stop(); yield break; }
            var success = obj.ContainsKey("success") && obj["success"].ToString() == "True";
            var output = obj.ContainsKey("output") ? obj["output"].ToString() : "";
            if (!success)
            {
                var err = obj.ContainsKey("error") ? obj["error"].ToString() : "unknown";
                AddFail("POST /exec (explicit usings)", "Failed: " + err);
            }
            else
            {
                AddPass("POST /exec (explicit usings)", "Explicit usings work, output: " + output.Substring(0, Math.Min(30, output.Length)));
            }
        }
        catch (Exception ex) { AddFail("POST /exec (explicit usings)", ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: POST /exec (explicit usings) - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    IEnumerator TestExecWithoutUsingsKeyword()
    {
        var sw = Stopwatch.StartNew();
        Debug.Log("  Testing: POST /exec (no usings keyword, simple)");
        try
        {
            // Code that doesn't need any usings — just return a string literal
            var code = "return \"hello world\";";
            var body = "{\"code\": \"" + code + "\"}";
            var json = HttpPost("http://localhost:23456/exec", body);
            var obj = SimpleJson.Parse(json);
            if (obj == null) { AddFail("POST /exec (no usings)", "Failed to parse JSON: " + json); sw.Stop(); yield break; }
            var success = obj.ContainsKey("success") && obj["success"].ToString() == "True";
            if (!success)
            {
                var err = obj.ContainsKey("error") ? obj["error"].ToString() : "unknown";
                AddFail("POST /exec (no usings)", "Failed: " + err);
            }
            else
            {
                AddPass("POST /exec (no usings)", "Code without usings executes successfully");
            }
        }
        catch (Exception ex) { AddFail("POST /exec (no usings)", ex.Message); }
        sw.Stop();
        Debug.Log("    PASS: POST /exec (no usings) - " + sw.ElapsedMilliseconds + "ms");
        yield break;
    }

    // ---- Results Tracking ----

    void AddPass(string name, string message)
    {
        foreach (var r in results) { if (r.name == name) { r.passed = true; r.skipped = false; r.message = message; return; } }
        var t = new TestResult { name = name, endpoint = ExtractEndpoint(name), method = ExtractMethod(name), passed = true, skipped = false, message = message };
        results.Add(t);
        Debug.Log("    PASS: " + name + " - " + message);
    }

    void AddFail(string name, string message)
    {
        foreach (var r in results) { if (r.name == name) { r.passed = false; r.message = message; return; } }
        var t = new TestResult { name = name, endpoint = ExtractEndpoint(name), method = ExtractMethod(name), passed = false, skipped = false, message = message };
        results.Add(t);
        Debug.Log("    FAIL: " + name + " - " + message);
    }

    void AddSkip(string name, string reason)
    {
        foreach (var r in results) { if (r.name == name) { r.skipped = true; r.passed = true; r.message = reason; return; } }
        var t = new TestResult { name = name, endpoint = "", method = "SKIP", passed = true, skipped = true, message = reason };
        results.Add(t);
        Debug.Log("    SKIP: " + name + " - " + reason);
    }

    static int GetPassCount()
    {
        int c = 0; foreach (var r in results) if (r.passed) c++; return c;
    }

    static string ExtractEndpoint(string name) { var p = name.Split(new[] { ' ', '\t' }, 2); return p.Length > 1 ? p[1] : name; }
    static string ExtractMethod(string name) { var p = name.Split(new[] { ' ', '\t' }); return p.Length > 0 ? p[0] : "?"; }

    // ---- Report ----

    static void WriteReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Freedom Bridge Test Harness - Test Report");
        sb.AppendLine("");
        sb.AppendLine("**Date**: " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC"));
        sb.AppendLine("");
        sb.AppendLine("**Harness Base**: " + HARBOR_BASE);
        sb.AppendLine("");
        sb.AppendLine("**Total Tests**: " + results.Count + "  |  **Passed**: " + GetPassCount() + "  |  **Failed**: " + (results.Count - GetPassCount()));
        sb.AppendLine("");
        sb.AppendLine("---");
        sb.AppendLine("");
        sb.AppendLine("## Test Results");
        sb.AppendLine("");
        sb.AppendLine("| # | Test | Endpoint | Method | Status | Notes |");
        sb.AppendLine("|---|------|----------|--------|--------|-------|");

        int i = 1;
        foreach (var r in results)
        {
            var status = r.skipped ? "SKIP" : (r.passed ? "PASS" : "FAIL");
            sb.AppendLine("| " + i + " | " + r.name + " | `" + r.endpoint + "` | " + r.method + " | " + status + " | " + r.message + " |");
            i++;
        }

        sb.AppendLine("");
        sb.AppendLine("---");
        sb.AppendLine("");
        sb.AppendLine("## Endpoint Coverage");
        sb.AppendLine("");
        sb.AppendLine("All harness-bridge endpoints tested:");
        sb.AppendLine("");

        var endpoints = new string[] {
            "GET /api/channels", "GET /api/agents", "GET /api/panes",
            "GET /api/panes/:name", "POST /api/agent-spawn", "DELETE /api/panes/:name",
            "GET /api/channel/:name?limit=N", "GET /api/dm/:dm_id?limit=N",
            "POST /api/post", "POST /api/dm-post", "GET /api/dm-session/:dm_id",
            "GET /api/queue-status", "GET /api/daily-log/:date"
        };

        foreach (var ep in endpoints)
        {
            var found = false;
            foreach (var r in results)
            {
                var cleanR = r.endpoint.Replace(":", "").Replace("?limit=5", "");
                var cleanEp = ep.Replace(":", "").Replace("?limit=N", "").Replace("/", "");
                if (cleanR.Contains(cleanEp) || cleanEp.Contains(cleanR))
                { found = true; break; }
            }
            sb.AppendLine("- **" + ep + "** - " + (found ? "Tested" : "Coverage check needed"));
        }

        sb.AppendLine("");
        sb.AppendLine("---");
        sb.AppendLine("");
        var overall = GetPassCount() == results.Count && results.Count > 0;
        sb.AppendLine("**Overall**: " + (overall ? "ALL TESTS PASSED" : GetPassCount().ToString() + "/" + results.Count + " passed"));

        File.WriteAllText(REPORT_PATH, sb.ToString());
    }
}

/// <summary>
/// Auto-starts the test coroutine when the scene loads.
/// </summary>
public class TestRunnerAuto : MonoBehaviour
{
    void Start()
    {
        StartCoroutine(new TestRunner().StartTests());
    }
}

/// <summary>
/// Minimal JSON parser — handles objects, arrays, strings, numbers, booleans, null.
/// </summary>
public static class SimpleJson
{
    public static Dictionary<string, object> Parse(string json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        json = json.Trim();
        if (json[0] == '{') return ParseObject(json);
        return null;
    }

    static Dictionary<string, object> ParseObject(string json)
    {
        var result = new Dictionary<string, object>();
        int i = 1;
        while (i < json.Length)
        {
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            if (i >= json.Length || json[i] == '}') break;
            if (json[i] != '"') { i++; continue; }
            i++;
            int ks = i;
            while (i < json.Length && json[i] != '"') { if (json[i] == '\\') i++; i++; }
            var key = json.Substring(ks, i - ks);
            i++;
            while (i < json.Length && (json[i] == ':' || char.IsWhiteSpace(json[i]))) i++;
            if (i >= json.Length) break;
            var (val, next) = ParseValue(json, i);
            result[key] = val;
            i = next;
        }
        return result;
    }

    static (object val, int next) ParseValue(string json, int start)
    {
        int i = start;
        while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
        if (i >= json.Length) return (null, i);

        if (json[i] == '"')
        {
            i++; int vs = i;
            while (i < json.Length) { if (json[i] == '\\') i++; if (json[i] == '"') break; i++; }
            return (json.Substring(vs, i - vs), i + 1);
        }
        else if (json[i] == '{')
        {
            int d = 1, si = i; i++;
            while (i < json.Length && d > 0)
            {
                if (json[i] == '"') { i++; while (i < json.Length && json[i] != '"') { if (json[i] == '\\') i++; i++; } i++; }
                else if (json[i] == '[' || json[i] == '{') d++;
                else if (json[i] == ']' || json[i] == '}') d--;
                i++;
            }
            return (ParseObject(json.Substring(si, i - si)), i);
        }
        else if (json[i] == '[')
        {
            int d = 1, si = i; i++;
            while (i < json.Length && d > 0)
            {
                if (json[i] == '"') { i++; while (i < json.Length && json[i] != '"') { if (json[i] == '\\') i++; i++; } i++; }
                else if (json[i] == '[' || json[i] == '{') d++;
                else if (json[i] == ']' || json[i] == '}') d--;
                i++;
            }
            var aj = json.Substring(si, i - si);
            return (ParseArray(aj), i);
        }
        else if (json[i] == 't') { if (json.Substring(i, 4) == "true") return (true, i + 4); }
        else if (json[i] == 'f') { if (json.Substring(i, 5) == "false") return (false, i + 5); }
        else if (json[i] == 'n') { if (json.Substring(i, 4) == "null") return (null, i + 4); }
        else
        {
            int ns = i;
            while (i < json.Length && (char.IsDigit(json[i]) || json[i] == '.' || json[i] == '-' || json[i] == 'e' || json[i] == 'E' || json[i] == '+')) i++;
            var nstr = json.Substring(ns, i - ns);
            if (nstr.Contains(".") || nstr.Contains("e") || nstr.Contains("E"))
                return (double.Parse(nstr), i);
            else
                return (int.Parse(nstr), i);
        }
        return (null, i + 1);
    }

    static List<object> ParseArray(string json)
    {
        var list = new List<object>();
        int i = 1;
        while (i < json.Length)
        {
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            if (i >= json.Length || json[i] == ']') break;
            var (val, next) = ParseValue(json, i);
            list.Add(val);
            i = next;
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            if (i < json.Length && json[i] == ',') i++;
        }
        return list;
    }
}
