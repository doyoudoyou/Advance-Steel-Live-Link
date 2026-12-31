using System.IO.Pipes;
using System.Text.Json;
using AsLiveLink.Contracts;

// usage: CrossSession <1|2>
//  1: create component X1 with 3 beams, save the DWG, print handles
//  2: (new AS process, same DWG) re-sync identical input -> expect unchanged + same handles; then change one -> updated
var phase = args.Length > 0 ? args[0] : "1";
var info = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetTempPath(), "asll_pipe.json"))).RootElement;
var client = new NamedPipeClientStream(".", info.GetProperty("pipe").GetString(), PipeDirection.InOut, PipeOptions.Asynchronous);
await client.ConnectAsync(10000);
var rd = new StreamReader(client); var wr = new StreamWriter(client) { AutoFlush = true };
int nextId = 1;
async Task<JsonElement> Rpc(string m, object p)
{
    await wr.WriteLineAsync(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = nextId++, method = m, @params = p }));
    return JsonDocument.Parse(await rd.ReadLineAsync()).RootElement.Clone();
}
int fails = 0;
void Check(string n, bool ok, string d = "") { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {n} {d}"); if (!ok) fails++; }

// readiness through the non-main-thread status call (no 30 s timeout while AS is busy)
var sw = System.Diagnostics.Stopwatch.StartNew();
bool ready = false;
for (int i = 0; i < 90 && !ready; i++)
{
    var st = await Rpc("status", new { });
    ready = st.GetProperty("result").GetProperty("ready").GetBoolean();
    if (!ready) await Task.Delay(1000);
}
Check("status ready", ready, $"after {sw.Elapsed.TotalSeconds:F1}s");
if (!ready) return 1;

const string Sec = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
BeamItem B(int i, double len = 3000) => new() { Index = i, Start = new[] { 0.0, i * 1000.0, 0 }, End = new[] { len, i * 1000.0, 0 }, Section = Sec };
var handleFile = Path.Combine(Path.GetTempPath(), "asll_cross_handles.json");

if (phase == "1")
{
    var r = await Rpc("beams.sync", new BeamSyncRequest { ComponentId = "X1", Items = new[] { B(0), B(1), B(2) } });
    if (!r.TryGetProperty("result", out var res1)) { Console.WriteLine("FAIL  sync error: " + r.GetRawText()); return 1; }
    var items = res1.GetProperty("items").EnumerateArray().ToList();
    Check("session1 create 3", items.All(i => i.GetProperty("status").GetString() == "created"), r.GetRawText());
    File.WriteAllText(handleFile, JsonSerializer.Serialize(items.ToDictionary(i => i.GetProperty("index").GetInt32().ToString(), i => i.GetProperty("handle").GetString())));
    var sv = await Rpc("doc.save", new { });
    Check("save queued", sv.TryGetProperty("result", out _), sv.GetRawText());
    await Task.Delay(8000);
}
else
{
    var saved = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(handleFile));
    var l = await Rpc("model.list", new { componentId = "X1" });
    Check("persisted: 3 tagged beams found after restart", l.GetProperty("result").GetArrayLength() == 3, l.GetRawText());
    var r = await Rpc("beams.sync", new BeamSyncRequest { ComponentId = "X1", Items = new[] { B(0), B(1), B(2) } });
    var items = r.GetProperty("result").GetProperty("items").EnumerateArray().ToList();
    Check("identical input -> unchanged", items.All(i => i.GetProperty("status").GetString() == "unchanged"), r.GetRawText());
    Check("handles identical to session 1", items.All(i => saved[i.GetProperty("index").GetInt32().ToString()] == i.GetProperty("handle").GetString()));
    var r2 = await Rpc("beams.sync", new BeamSyncRequest { ComponentId = "X1", Items = new[] { B(0), B(1, 5000), B(2) } });
    var s2 = string.Join(",", r2.GetProperty("result").GetProperty("items").EnumerateArray().Select(i => i.GetProperty("status").GetString()));
    Check("changed one -> only it updated", s2 == "unchanged,updated,unchanged", s2);
    var d = await Rpc("component.delete", new { componentId = "X1" });
    Check("cleanup delete 3", d.GetProperty("result").GetProperty("deleted").GetInt32() == 3);
}
Console.WriteLine(fails == 0 ? "RESULT: PASS" : $"RESULT: FAIL ({fails})");
return fails == 0 ? 0 : 1;
