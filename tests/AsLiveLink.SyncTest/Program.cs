using System.IO.Pipes;
using System.Text.Json;
using AsLiveLink.Contracts;

// End-to-end sync test against a running AS2027 with the AsLiveLink.Server pipe started.
// Everything runs on a disposable DWG. Exit code 0 = all checks passed.

var info = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetTempPath(), "asll_pipe.json"))).RootElement;
var pipe = info.GetProperty("pipe").GetString();
var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
await client.ConnectAsync(10000);
var rd = new StreamReader(client);
var wr = new StreamWriter(client) { AutoFlush = true };
int nextId = 1;
var jopt = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

async Task<JsonElement> Rpc(string method, object prms)
{
    var id = nextId++;
    await wr.WriteLineAsync(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = prms }));
    var line = await rd.ReadLineAsync();
    return JsonDocument.Parse(line).RootElement.Clone();
}

int fails = 0;
void Check(string name, bool ok, string detail = "")
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name} {detail}");
    if (!ok) fails++;
}
string Statuses(JsonElement r) => string.Join(",", r.GetProperty("result").GetProperty("items").EnumerateArray().Select(i => $"{i.GetProperty("index").GetInt32()}:{i.GetProperty("status").GetString()}"));

const string Sec = "Universal Beam BS EN10210-2 1990#@§@#UB254X146X31";
BeamItem B(int i, double len = 3000) => new() { Index = i, Start = new[] { 0.0, i * 1000.0, 0 }, End = new[] { len, i * 1000.0, 0 }, Section = Sec };

// wait for AS document registration (Phase 0.2 guard)
JsonElement hello = default;
for (int t = 0; t < 60; t++)
{
    hello = await Rpc("hello", new { });
    if (hello.TryGetProperty("result", out var hr) && hr.GetProperty("documentRegistered").GetBoolean()) break;
    Console.WriteLine("waiting for AS main thread / document: " + hello.GetRawText());
    await Task.Delay(2000);
}
Check("hello: document registered", hello.TryGetProperty("result", out var hr2) && hr2.GetProperty("documentRegistered").GetBoolean(), hello.GetRawText());
if (fails > 0) return 1;

// guard: sync before anything exists, empty list
var l0 = await Rpc("model.list", new { componentId = "T1" });
Check("list empty at start", l0.GetProperty("result").GetArrayLength() == 0);

// 1. create 3
var r1 = await Rpc("beams.sync", new BeamSyncRequest { ComponentId = "T1", Items = new[] { B(0), B(1), B(2) } });
Check("create 3", Statuses(r1) == "0:created,1:created,2:created", Statuses(r1));
var h1 = r1.GetProperty("result").GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("index").GetInt32(), i => i.GetProperty("handle").GetString());

// 2. same input -> unchanged, same handles
var r2 = await Rpc("beams.sync", new BeamSyncRequest { ComponentId = "T1", Items = new[] { B(0), B(1), B(2) } });
var h2 = r2.GetProperty("result").GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("index").GetInt32(), i => i.GetProperty("handle").GetString());
Check("resync unchanged", Statuses(r2) == "0:unchanged,1:unchanged,2:unchanged", Statuses(r2));
Check("handles stable when unchanged", h1.All(kv => h2[kv.Key] == kv.Value));

// 3. change item 1 length -> only that one updated
var r3 = await Rpc("beams.sync", new BeamSyncRequest { ComponentId = "T1", Items = new[] { B(0), B(1, 4500), B(2) } });
Check("update one", Statuses(r3) == "0:unchanged,1:updated,2:unchanged", Statuses(r3));
var l3 = await Rpc("model.list", new { componentId = "T1" });
var len1 = l3.GetProperty("result").EnumerateArray().First(x => x.GetProperty("idx").GetInt32() == 1).GetProperty("length").GetDouble();
Check("updated length read back = 4500", Math.Abs(len1 - 4500) < 1e-6, len1.ToString());

// 4. drop item 2 -> deleted
var r4 = await Rpc("beams.sync", new BeamSyncRequest { ComponentId = "T1", Items = new[] { B(0), B(1, 4500) } });
Check("remove one", r4.GetProperty("result").GetProperty("deleted").GetInt32() == 1, r4.GetRawText());
Check("2 remain", (await Rpc("model.list", new { componentId = "T1" })).GetProperty("result").GetArrayLength() == 2);

// 5. second component isolated
var r5 = await Rpc("beams.sync", new BeamSyncRequest { ComponentId = "T2", Items = new[] { B(0) } });
Check("component T2 created", Statuses(r5) == "0:created");
Check("T1 untouched by T2", (await Rpc("model.list", new { componentId = "T1" })).GetProperty("result").GetArrayLength() == 2);

// 6. invalid section -> rejected, nothing written
var bad = B(5); bad.Section = "Nope#@§@#XYZ999";
var r6 = await Rpc("beams.sync", new BeamSyncRequest { ComponentId = "T3", Items = new[] { B(4), bad } });
Check("invalid section rejected", r6.TryGetProperty("error", out var e6) && e6.GetProperty("code").GetInt32() == ErrorCodes.Rejected, r6.GetRawText());
Check("nothing written for T3", (await Rpc("model.list", new { componentId = "T3" })).GetProperty("result").GetArrayLength() == 0);

// 7. other validation
var r7 = await Rpc("beams.sync", new BeamSyncRequest { ComponentId = "T3", Items = new[] { new BeamItem { Index = 0, Start = new[] { 0.0, 0, 0 }, End = new[] { 0.0, 0, 0 }, Section = Sec } } });
Check("zero-length rejected", r7.TryGetProperty("error", out var e7) && e7.GetProperty("code").GetInt32() == ErrorCodes.Rejected, r7.GetRawText());
var r8 = await Rpc("beams.sync", new BeamSyncRequest { ComponentId = "T3", Items = new[] { B(0), B(0) } });
Check("duplicate index rejected", r8.TryGetProperty("error", out _));
var r9 = await Rpc("beams.sync", new BeamSyncRequest { ComponentId = "", Items = new[] { B(0) } });
Check("empty ComponentId rejected", r9.TryGetProperty("error", out var e9) && e9.GetProperty("code").GetInt32() == ErrorCodes.InvalidParams, r9.GetRawText());

// 8. protocol errors
await wr.WriteLineAsync("{not json");
var pe = JsonDocument.Parse(await rd.ReadLineAsync()).RootElement;
Check("malformed JSON -> -32700", pe.GetProperty("error").GetProperty("code").GetInt32() == ErrorCodes.ParseError, pe.GetRawText());
var mn = await Rpc("nope", new { });
Check("unknown method -> -32601", mn.GetProperty("error").GetProperty("code").GetInt32() == ErrorCodes.MethodNotFound);

// 9. delete component
var rd1 = await Rpc("component.delete", new { componentId = "T1" });
Check("delete T1 (2 objects)", rd1.GetProperty("result").GetProperty("deleted").GetInt32() == 2, rd1.GetRawText());
Check("T1 gone, T2 remains", (await Rpc("model.list", new { componentId = "T1" })).GetProperty("result").GetArrayLength() == 0
    && (await Rpc("model.list", new { componentId = "T2" })).GetProperty("result").GetArrayLength() == 1);

// 10. total model: only T2's single beam
var all = await Rpc("model.list", new { });
Check("final model has exactly 1 tagged beam", all.GetProperty("result").GetArrayLength() == 1, all.GetRawText());

Console.WriteLine(fails == 0 ? "RESULT: PASS" : $"RESULT: FAIL ({fails})");
return fails == 0 ? 0 : 1;
