using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;

var info = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetTempPath(), "asll_pipe.json"))).RootElement;
var pipe = info.GetProperty("pipe").GetString();
Console.WriteLine($"target pipe={pipe} pid={info.GetProperty("pid").GetInt32()}");

async Task<(NamedPipeClientStream, StreamReader, StreamWriter)> Connect()
{
    var c = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
    await c.ConnectAsync(10000);
    return (c, new StreamReader(c), new StreamWriter(c) { AutoFlush = true });
}
async Task<string> Call(StreamReader r, StreamWriter w, int id, string method, string prms = "{}")
{
    await w.WriteLineAsync($"{{\"jsonrpc\":\"2.0\",\"id\":{id},\"method\":\"{method}\",\"params\":{prms}}}");
    return await r.ReadLineAsync();
}
static string Stats(List<double> ms)
{
    ms.Sort();
    return $"n={ms.Count} avg={ms.Average():F2}ms p50={ms[ms.Count / 2]:F2} p95={ms[(int)(ms.Count * 0.95)]:F2} max={ms[^1]:F2}";
}

int fails = 0;
// 1) ping on pipe thread, 1000x
var (c1, r1, w1) = await Connect();
var lat = new List<double>();
for (int i = 0; i < 1000; i++)
{
    var sw = Stopwatch.StartNew();
    var rep = await Call(r1, w1, i, "ping");
    lat.Add(sw.Elapsed.TotalMilliseconds);
    if (!rep.Contains("\"pong\":true") || !rep.Contains($"\"id\":{i},")) fails++;
}
Console.WriteLine("ping(pipe thread)  " + Stats(lat));

// 2) main.info on AutoCAD main thread, 1000x
lat = new List<double>(); int notMain = 0;
for (int i = 0; i < 1000; i++)
{
    var sw = Stopwatch.StartNew();
    var rep = await Call(r1, w1, i, "hello");
    lat.Add(sw.Elapsed.TotalMilliseconds);
    if (!rep.Contains("\"documentRegistered\":true")) notMain++;
    if (!rep.Contains($"\"id\":{i},")) fails++;
}
Console.WriteLine("main.info(main thr) " + Stats(lat) + $" notMain={notMain}");
Console.WriteLine("sample: " + await Call(r1, w1, 9999, "hello"));

// 3) 4 parallel clients x 250 main.info
var tasks = Enumerable.Range(0, 4).Select(async k =>
{
    var (c, r, w) = await Connect();
    int bad = 0;
    for (int i = 0; i < 250; i++)
    {
        var rep = await Call(r, w, i, "hello");
        if (!rep.Contains("\"documentRegistered\":true") || !rep.Contains($"\"id\":{i},")) bad++;
    }
    c.Dispose();
    return bad;
}).ToArray();
var sw3 = Stopwatch.StartNew();
int bad3 = (await Task.WhenAll(tasks)).Sum();
Console.WriteLine($"parallel 4x250 main.info: {sw3.ElapsedMilliseconds}ms bad={bad3}");
fails += bad3;

// 4) a long main-thread job must not block pipe-thread pings from another client
var (c2, r2, w2) = await Connect();
var longJob = Call(r1, w1, 1, "main.sleep", "{\"ms\":3000}");
await Task.Delay(300);
var swp = Stopwatch.StartNew();
var pr = await Call(r2, w2, 2, "ping");
Console.WriteLine($"ping during 3s main-thread job: {swp.ElapsedMilliseconds}ms ok={pr.Contains("pong")}");
Console.WriteLine("long job result: " + await longJob);

// 5) malformed input / unknown method
Console.WriteLine("unknown: " + await Call(r2, w2, 3, "nope"));
await w2.WriteLineAsync("{not json");
Console.WriteLine("malformed: " + await r2.ReadLineAsync());

Console.WriteLine("shutdown: " + await Call(r2, w2, 4, "shutdown"));
Console.WriteLine(fails == 0 ? "RESULT: PASS" : $"RESULT: FAIL ({fails})");
return fails == 0 ? 0 : 1;
