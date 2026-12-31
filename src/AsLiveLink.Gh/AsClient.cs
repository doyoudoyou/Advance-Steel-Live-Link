using System.IO.Pipes;
using System.Text.Json;
using AsLiveLink.Contracts;

namespace AsLiveLink.Gh;

public class AsException : Exception
{
    public int Code { get; }
    public AsException(int code, string msg) : base(msg) { Code = code; }
}

/// <summary>Blocking JSON-RPC client for the AS2027 server pipe. One instance per Rhino process; calls are serialized.</summary>
public sealed class AsClient
{
    public static readonly AsClient Instance = new();
    static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true };
    readonly object _gate = new();
    NamedPipeClientStream _pipe; StreamReader _rd; StreamWriter _wr; int _id; string _pipeName;

    public static string DiscoveryFile => Path.Combine(Path.GetTempPath(), "asll_pipe.json");

    void Disconnect() { try { _pipe?.Dispose(); } catch { } _pipe = null; _rd = null; _wr = null; }

    void Connect()
    {
        if (!File.Exists(DiscoveryFile)) throw new AsException(-1, "Advance Steel server not found (no discovery file). Start AS2027 and load the ASLL server.");
        using var d = JsonDocument.Parse(File.ReadAllText(DiscoveryFile));
        var proto = d.RootElement.GetProperty("protocol").GetInt32();
        if (proto != Protocol.Version) throw new AsException(-1, $"Protocol mismatch: server {proto}, client {Protocol.Version}");
        _pipeName = d.RootElement.GetProperty("pipe").GetString();
        _pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.None);
        try { _pipe.Connect(2000); }
        catch (Exception)
        {
            // 1.0: two AS were open and the one named in the discovery file was closed: the other one is still serving.
            // Fall back to the pipe of any running AS process (pipe name AsLiveLink-<acad pid>), newest process first.
            Disconnect();
            var stale = _pipeName;
            var alt = System.Diagnostics.Process.GetProcessesByName("acad")
                .OrderByDescending(p => { try { return p.StartTime; } catch { return DateTime.MinValue; } })
                .Select(p => "AsLiveLink-" + p.Id).Where(n => n != stale).ToList();
            foreach (var n in alt)
            {
                var c = new NamedPipeClientStream(".", n, PipeDirection.InOut, PipeOptions.None);
                try { c.Connect(500); _pipe = c; _pipeName = n; break; } catch { c.Dispose(); }
            }
            if (_pipe == null) throw new AsException(-1, $"Cannot connect to {stale} (stale discovery file? AS closed?)");
        }
        _rd = new StreamReader(_pipe, new System.Text.UTF8Encoding(false));
        _wr = new StreamWriter(_pipe, new System.Text.UTF8Encoding(false)) { AutoFlush = true };
    }

    /// <summary>Adds "session" (SessionIds) to params that carry a componentId of a live component (2026-12-11).</summary>
    static object WithSession(object prms)
    {
        try
        {
            if (prms == null) return prms;
            var node = prms is JsonElement je ? System.Text.Json.Nodes.JsonNode.Parse(je.GetRawText()) : JsonSerializer.SerializeToNode(prms);
            if (node is not System.Text.Json.Nodes.JsonObject o || o.ContainsKey("session")) return prms;
            var cid = (o["componentId"] ?? o["ComponentId"])?.GetValue<string>();
            var s = SessionIds.For(cid);
            if (s == null) return prms;
            o["session"] = s; return o;
        }
        catch { return prms; }
    }

    JsonElement Raw(string method, object prms, int timeoutMs)
    {
        lock (_gate)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (_pipe == null || !_pipe.IsConnected) { Disconnect(); Connect(); }
                    var id = ++_id;
                    _wr.WriteLine(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = WithSession(prms) }));
                    var task = _rd.ReadLineAsync();
                    if (!task.Wait(timeoutMs)) { Disconnect(); throw new AsException(-1, $"'{method}' timed out after {timeoutMs} ms (AS busy or showing a dialog?)"); }
                    var line = task.Result ?? throw new IOException("pipe closed");
                    return JsonDocument.Parse(line).RootElement.Clone();
                }
                catch (IOException) when (attempt == 0) { Disconnect(); } // one reconnect on a broken pipe
            }
        }
    }

    public T Call<T>(string method, object prms, int timeoutMs = 40000)
    {
        var r = Raw(method, prms, timeoutMs);
        if (r.TryGetProperty("error", out var e)) throw new AsException(e.GetProperty("code").GetInt32(), e.GetProperty("message").GetString());
        return JsonSerializer.Deserialize<T>(r.GetProperty("result").GetRawText(), Opt);
    }

    /// <summary>Scripting/test helper: params and result are raw JSON strings.</summary>
    public string CallJson(string method, string paramsJson, int timeoutMs = 40000)
    {
        using var p = JsonDocument.Parse(string.IsNullOrWhiteSpace(paramsJson) ? "{}" : paramsJson);
        var r = Raw(method, p.RootElement.Clone(), timeoutMs);
        if (r.TryGetProperty("error", out var e)) throw new AsException(e.GetProperty("code").GetInt32(), e.GetProperty("message").GetString());
        return r.GetProperty("result").GetRawText();
    }

    public (bool ready, string document) Status()
    {
        var r = Raw("status", new { }, 3000);
        if (r.TryGetProperty("error", out var e)) throw new AsException(e.GetProperty("code").GetInt32(), e.GetProperty("message").GetString());
        var res = r.GetProperty("result");
        ServerVersion = res.TryGetProperty("version", out var v) ? v.GetString() : "(older than 0.1.0-test.3)";
        return (res.GetProperty("ready").GetBoolean(), res.GetProperty("document").GetString());
    }

    /// <summary>Server DLL version seen on the last status call (null before the first call).</summary>
    public string ServerVersion { get; private set; }

    /// <summary>Non-null when the AS Server DLL and this plugin come from different builds.</summary>
    public string VersionMismatch => ServerVersion != null && ServerVersion != LiveLinkInfo.PluginVersion
        ? $"Version mismatch: Grasshopper plugin {LiveLinkInfo.PluginVersion}, Advance Steel server {ServerVersion}. NETLOAD the AsLiveLink.Server.dll from the same package."
        : null;

    /// <summary>Returns null if ready, otherwise a human-readable reason.</summary>
    public string CheckReady()
    {
        try { var (ready, _) = Status(); return ready ? null : "Advance Steel is running but its document is not registered yet (wait a few seconds)."; }
        catch (AsException ex) { return ex.Message; }
        catch (Exception ex) { Disconnect(); return ex.Message; }
    }
}
