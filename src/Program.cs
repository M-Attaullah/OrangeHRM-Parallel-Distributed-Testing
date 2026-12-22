using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace OrangePdc;

record Case(int Id, string Name, Action<BrowserSession> Verify);
record Result(int Id, string Name, bool Passed, long Milliseconds, int Worker, string Detail);
record Run(string Mode, string Target, int Tests, int Workers, double Seconds, string Runtime, Result[] Results);

record Config(string Mode, string Target, string Url, int Count, int Workers, string Out, bool Headed)
{
    public static Config Parse(string[] args)
    {
        if (args.Length < 1 || !new[] { "seq", "tpl", "mpi" }.Contains(args[0]))
            throw new ArgumentException("First argument must be seq, tpl or mpi.");
        var opts = new Dictionary<string, string>();
        for (int i = 1; i < args.Length; i += 2)
        {
            if (i + 1 == args.Length || !new[] { "--target", "--url", "--count", "--workers", "--out", "--headed" }.Contains(args[i]) || !opts.TryAdd(args[i], args[i + 1]))
                throw new ArgumentException("Unknown, incomplete or repeated option: " + args[i]);
        }
        string Read(string k, string d) => opts.GetValueOrDefault(k, d);
        int Number(string k, int d, int low, int high) => int.TryParse(Read(k, d.ToString()), out var n) && n >= low && n <= high ? n : throw new ArgumentException($"{k}: enter {low} through {high}.");
        var target = Read("--target", "fixture");
        if (target != "fixture" && target != "orangehrm") throw new ArgumentException("--target must be fixture or orangehrm.");
        var rawUrl = Read("--url", target == "fixture" ? "http://127.0.0.1:8765" : "http://127.0.0.1:8080");
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https") || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new ArgumentException("Supply an HTTP(S) app base URL, with no credential, query or fragment.");
        if (target == "fixture" && !uri.IsLoopback) throw new ArgumentException("The fixture must be on this computer.");
        if (uri.Host.EndsWith("orangehrmlive.com", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Use your own lab OrangeHRM instance, not the shared public demo.");
        if (!uri.IsLoopback && Environment.GetEnvironmentVariable("PDC_AUTHORIZED_LAB") != "1")
            throw new ArgumentException("Set PDC_AUTHORIZED_LAB=1 only for a lab server you have permission to test.");
        return new(args[0], target, uri.AbsoluteUri.TrimEnd('/'), Number("--count", 30, 1, 30), Number("--workers", 2, 1, 4), Read("--out", "results"), bool.Parse(Read("--headed", "false")));
    }
}

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "--help" or "-h")
        {
            Console.WriteLine("OrangeHRM PDC | seq, tpl or mpi");
            Console.WriteLine("  seq --target fixture --count 10 --out results");
            Console.WriteLine("  tpl --target orangehrm --url http://127.0.0.1:8080 --count 30 --workers 2");
            Console.WriteLine("For mpi, launch through mpiexec/mpirun with 2-5 processes. Rank 0 coordinates.");
            return 0;
        }
        try
        {
            var config = Config.Parse(args);
            Case[] catalog = Cases.All();
            if (catalog.Length != 30 || !catalog.Select(c => c.Id).SequenceEqual(Enumerable.Range(1, 30)))
                throw new InvalidOperationException("Expected 30 uniquely numbered tests.");
            // All modes use the same ordered catalogue, so changing the scheduler does not change the test workload.
            var suite = catalog.Take(config.Count).ToArray();
            if (config.Mode == "mpi") return RunMpi(args, config, suite);
            int workers = config.Mode == "seq" ? 1 : Math.Min(config.Workers, suite.Length);
            // Measure suite wall time, including browser creation and disposal; write result files after the timer stops.
            var watch = Stopwatch.StartNew();
            DemoEvents.Emit(() => new { type = "mode_start", mode = config.Mode, workers, cases = suite.Length });
            var lanes = new Result[workers][];
            if (config.Mode == "seq") lanes[0] = RunLane(config, suite, 1);
            // Each TPL lane runs its round-robin slice and writes to its own slot. Parallel.For joins all lanes before Save.
            else Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, worker =>
                lanes[worker] = RunLane(config, suite.Where((_, i) => i % workers == worker), worker + 1));
            watch.Stop();
            return Save(config, suite, workers, watch.Elapsed.TotalSeconds, "NET / Selenium", lanes.SelectMany(x => x));
        }
        catch (Exception e) { Console.Error.WriteLine("ERROR: " + e.Message); return 2; }
    }

    static Result[] RunLane(Config cfg, IEnumerable<Case> lane, int worker)
    {
        var tests = lane.ToArray();
        if (tests.Length == 0) return [];
        BrowserSession browser;
        try { browser = new BrowserSession(cfg); }
        catch (Exception e)
        {
            var blocked = tests.Select(c => new Result(c.Id, c.Name, false, 0, worker, "Browser setup: " + e.Message.Split('\n')[0])).ToArray();
            foreach (var item in blocked) EmitCaseEnd(cfg.Mode, item);
            return blocked;
        }
        // One browser per lane avoids concurrent commands against a single WebDriver session.
        using (browser)
        {
            List<Result> result = [];
            foreach (var t in tests)
            {
                var watch = Stopwatch.StartNew();
                DemoEvents.Emit(() => new { type = "case_start", mode = cfg.Mode, worker, caseId = t.Id, name = t.Name });
                try
                {
                    browser.Reset();
                    t.Verify(browser);
                    result.Add(new(t.Id, t.Name, true, watch.ElapsedMilliseconds, worker, "Expected result matched"));
                }
                catch (Exception e) { result.Add(new(t.Id, t.Name, false, watch.ElapsedMilliseconds, worker, e.Message.Split('\n')[0])); }
                EmitCaseEnd(cfg.Mode, result[^1]);
            }
            return result.ToArray();
        }
    }

    static void EmitCaseEnd(string mode, Result r) =>
        DemoEvents.Emit(() => new { type = "case_end", mode, worker = r.Worker, caseId = r.Id, name = r.Name, passed = r.Passed, ms = r.Milliseconds });

    static int RunMpi(string[] args, Config cfg, Case[] suite)
    {
        using var mpi = MpiSession.Open(args);
        // Rank 0 only dispatches and collects. With three MPI ranks there are two browser workers.
        int workers = mpi.Size - 1;
        if (workers < 1 || workers > 4) throw new ArgumentException("Run MPI with 2-5 ranks: one coordinator and 1-4 workers.");
        int active = Math.Min(workers, suite.Length);
        // Workers receive case IDs (tag 10), execute their share and return result rows (tag 20).
        if (mpi.Rank != 0)
        {
            int[] ids = JsonSerializer.Deserialize<int[]>(mpi.Receive(0, 10)) ?? [];
            var results = RunLane(cfg, ids.Select(id => suite[id - 1]), mpi.Rank);
            mpi.Send(0, 20, JsonSerializer.Serialize(results));
            return 0;
        }
        var watch = Stopwatch.StartNew();
        DemoEvents.Emit(() => new { type = "mode_start", mode = cfg.Mode, workers = active, cases = suite.Length });
        for (int rank = 1; rank <= workers; rank++)
        {
            int current = rank;
            int[] ids = rank > active ? [] : suite.Where((_, i) => i % active == current - 1).Select(t => t.Id).ToArray();
            mpi.Send(rank, 10, JsonSerializer.Serialize(ids));
            DemoEvents.Emit(() => new { type = "dispatch", mode = cfg.Mode, worker = current, ids });
        }
        // Rank 0 waits for one reply per rank before aggregating and writing any output.
        var collected = new List<Result>();
        for (int rank = 1; rank <= workers; rank++)
        {
            var returned = JsonSerializer.Deserialize<Result[]>(mpi.Receive(rank, 20)) ?? [];
            collected.AddRange(returned);
            int worker = rank;
            // This event is emitted by the coordinator only after receiving actual worker results.
            DemoEvents.Emit(() => new { type = "collect", mode = cfg.Mode, worker, ids = returned.Select(r => r.Id).ToArray() });
        }
        watch.Stop();
        return Save(cfg, suite, active, watch.Elapsed.TotalSeconds, mpi.Runtime, collected);
    }

    static int Save(Config cfg, Case[] expected, int workers, double seconds, string runtime, IEnumerable<Result> received)
    {
        // Sort away scheduling order and reject missing/duplicated IDs before producing comparable files.
        var rows = received.OrderBy(r => r.Id).ToArray();
        if (!rows.Select(r => r.Id).SequenceEqual(expected.Select(c => c.Id)))
            throw new InvalidOperationException("Result IDs did not match the selected tests exactly once.");
        var run = new Run(cfg.Mode, cfg.Target, expected.Length, workers, seconds, runtime, rows);
        Directory.CreateDirectory(cfg.Out);
        var prefix = Path.Combine(cfg.Out, $"{cfg.Target}_{cfg.Mode}_{cfg.Count:D2}_{workers}w");
        File.WriteAllText(prefix + ".json", JsonSerializer.Serialize(run, new JsonSerializerOptions { WriteIndented = true }));
        static string Csv(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";
        File.WriteAllLines(prefix + ".csv", new[]{"id,name,passed,milliseconds,worker,detail"}.Concat(rows.Select(r => $"{r.Id},{Csv(r.Name)},{(r.Passed ? "true" : "false")},{r.Milliseconds},{r.Worker},{Csv(r.Detail)}")));
        foreach (var row in rows) Console.WriteLine($"{row.Id:D2} {(row.Passed ? "PASS" : "FAIL")} W{row.Worker} {row.Name}{(row.Passed ? "" : " | " + row.Detail)}");
        int passed = rows.Count(r => r.Passed);
        Console.WriteLine($"{cfg.Target} | {cfg.Mode} | {passed}/{rows.Length} passed | {workers} active worker(s) | {seconds.ToString("F3", CultureInfo.InvariantCulture)} s");
        DemoEvents.Emit(() => new { type = "mode_done", mode = cfg.Mode, seconds, workers, cases = rows.Length,
            counts = new { passed, total = rows.Length }, ok = passed == rows.Length });
        return passed == rows.Length ? 0 : 1;
    }
}
