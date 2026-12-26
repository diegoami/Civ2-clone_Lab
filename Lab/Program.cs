using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Civ2engine;
using Civ2engine.IO;
using Civ2engine.SaveLoad.SavFile;
using Model.Core;
using Model.Core.GameRules;
using Neo.IronLua;

static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
static string Fingerprint(object obj) => Hash(JsonSerializer.SerializeToUtf8Bytes(obj));
static void Require(bool ok, string error)
{
    if (!ok) throw new InvalidDataException(error);
}
try
{
    Require(args.Length is 7 or 8, "Usage: Lab SAVE RESOURCES OUT SEAT SEED ROUNDS SECONDS [policy.lua|record.jsonl]");
    var file = Path.GetFullPath(args[0]);
    var root = Path.GetFullPath(args[1]);
    var output = Path.GetFullPath(args[2]);
    int seat = int.Parse(args[3]), seed = int.Parse(args[4]), rounds = int.Parse(args[5]), seconds = int.Parse(args[6]);
    Require(rounds is >= 0 and <= 10000 && seconds is >= 1 and <= 86400, "Invalid bounds");
    var policy = Path.GetFullPath(args.Length == 8 ? args[7] : Path.Combine(AppContext.BaseDirectory, "settle.lua"));
    var replay = policy.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase);
    Require(Directory.Exists(root) && File.Exists(policy), "Missing inputs");
    var input = File.ReadAllBytes(file);
    Require(input.Length > 12 && input.AsSpan(0,8).SequenceEqual("CIVILIZE"u8), "Expected a classic save");
    var script = replay ? "" : File.ReadAllText(policy);
    Directory.CreateDirectory(output);
    using var log = new StreamWriter(new FileStream(Path.Combine(output, "record.jsonl"), FileMode.CreateNew));
    using var prior = replay ? File.OpenText(policy) : null;
    using var deadline = new Timer(_ => { Console.Error.WriteLine("timeout"); Environment.Exit(124); },
        null, TimeSpan.FromSeconds(seconds), Timeout.InfiniteTimeSpan);
    Directory.SetCurrentDirectory(AppContext.BaseDirectory);
    var paths = new[] { Path.GetDirectoryName(file)!, root }.Distinct().ToArray();
    Settings.SearchPaths = paths;
    var ruleset = new Ruleset("lab", new(), paths);
    Labels.UpdateLabels(ruleset);
    var game = (Game)new ClassicSavFile().LoadGame(input, ruleset, RulesParser.ParseRules(ruleset));
    if (rounds == 0 && seat == 0) seat = game.GetPlayerCiv.Id;
    Require(game.GetPlayerCiv?.Id == seat && game.GetActiveCiv.Id == seat, "Save seat mismatch");
    Require(!game.Maps.Any(m => m.MapRevealed) || rounds == 0, "Revealed map");
    var resources = paths.Append(Path.Combine(AppContext.BaseDirectory, "Scripts"))
        .SelectMany((dir, index) => Directory.GetFiles(dir)
            .Where(p => new[]{".txt", ".lua"}.Contains(Path.GetExtension(p).ToLowerInvariant()))
            .Order(StringComparer.Ordinal).Select(p => new {index, name=Path.GetFileName(p), hash=Hash(File.ReadAllBytes(p))}));
    if (rounds == 0)
    {
        // Diagnostic material is kept separate from the policy and the replay.
        var scenario = game.ScenarioData;
        var probe = new {
            version = input[10], save = Hash(input), seat, turn = game.TurnNumber,
            maps = game.Maps.Select(m => new {m.MapIndex, m.XDim, m.YDim}),
            units = game.AllCivilizations.Sum(c => c.Units.Count()),
            cities = game.AllCities.Count(), deadline = scenario?.MaxTurns,
            events = scenario?.Events.Count, protagonist = scenario?.ObjectiveProtagonist,
            objectives = scenario?.ObjectiveVictory, wonders = scenario?.CountWondersAsObjectives,
            thresholds = new[] {scenario?.NoObjectivesDecisiveVictory, scenario?.NoObjectivesMarginalVictory,
                scenario?.NoObjectivesMarginalDefeat, scenario?.NoObjectivesDecisiveDefeat},
            byOwner = game.AllCities.GroupBy(c => c.OwnerId)
                .ToDictionary(g => g.Key, g => g.Sum(c => c.Objective)),
            outcome = "unknown", status = "parsed only"
        };
        File.WriteAllText(Path.Combine(output, "probe.json"), JsonSerializer.Serialize(probe));
    }
    int line = 0;
    string Next() => prior!.ReadLine() ?? throw new InvalidDataException($"Truncated at {line}");
    void Emit(object item)
    {
        line++;
        var text = JsonSerializer.Serialize(item);
        if (replay) Require(Next() == text, $"Divergence at record {line}");
        log.WriteLine(text);
    }
    string policyId = replay ? JsonDocument.Parse(prior!.ReadLine()!).RootElement.GetString()! : Hash(Encoding.UTF8.GetBytes(script));
    log.WriteLine(JsonSerializer.Serialize(policyId));
    Emit(new {format=1, build=typeof(Game).Assembly.ManifestModule.ModuleVersionId, host=typeof(Program).Assembly.ManifestModule.ModuleVersionId,
        save=Hash(input), resources=Fingerprint(resources), version=input[10], seat, seed, rounds,
        maps=game.Maps.Count, deadline=game.ScenarioData?.MaxTurns, events=game.ScenarioData?.Events.Count,
        controller="local Lua", opponents="unrestricted AI", observation="restricted-unit-v1", outcome="unknown"});
    game.Random = new FastRandom(seed);
    if (game.CityNames.Count == 0)
        foreach (var c in game.AllCivilizations)
            game.CityNames[c.TribeName.ToUpperInvariant()] = Enumerable.Range(1,100).Select(i=>$"Town{c.Id}_{i}").ToList();
    using var lua = new Lua();
    var env = lua.CreateEnvironment();
    ((AiPlayer)game.ActivePlayer).SeatPolicy = obs =>
    {
        Emit(obs);
        string order;
        if (replay) order = JsonSerializer.Deserialize<string>(Next())!;
        else
        {
            env["canFound"] = obs.CanFound;
            env["visibleCities"] = obs.VisibleCities;
            env["turn"] = obs.Turn;
            env["unitId"] = obs.Unit;
            env["x"] = obs.X;
            env["y"] = obs.Y;
            env["map"] = obs.Map;
            order = (string)env.DoChunk(script, "seat.lua")[0];
        }
        line++;
        log.WriteLine(JsonSerializer.Serialize(order));
        return order;
    };
    void State()
    {
        var civs = game.AllCivilizations.Select(c => new { c.Id, c.Money, c.Alive, c.ReseachingAdvance,
            cities=c.Cities.Select(t=>new {t.X,t.Y,t.MapIndex,t.Size,t.Name}),
            units=c.Units.Select(u=>new {u.Id,u.X,u.Y,u.MapIndex,u.Name,u.MovePoints,u.Order})});
        Emit(new { turn=game.TurnNumber, cities=game.AllCities.Count(), units=game.AllCivilizations.Sum(c=>c.Units.Count),
            state=Fingerprint(civs)});
        log.Flush();
    }
    game.Scheduler.RunImmediately=false;
    var timer = Stopwatch.StartNew();
    int start = game.TurnNumber, last = start, steps = 0;
    State();
    if (rounds > 0) game.StartPlayerTurn(game.ActivePlayer);
    while (game.TurnNumber - start < rounds)
    {
        Require(++steps <= 10000000 && game.AllCivilizations.Any(c=>c.Alive), "Empty or stalled game");
        Require(game.Scheduler.RunNext(), $"No step at {last}, held={game.Scheduler.IsHeld}");
        if (game.TurnNumber != last) { last=game.TurnNumber; State(); }
    }
    Require(!replay || prior!.ReadLine() == null, "Trailing records");
    timer.Stop();
    log.Close();
    // Export only allowlisted observations and validated orders after the run succeeds.
    var export = Stopwatch.StartNew();
    var views = new List<object>();
    using (var reader = new StreamReader(Path.Combine(output, "record.jsonl")))
    {
        reader.ReadLine();
        reader.ReadLine();
        while (reader.ReadLine() is { } raw)
        {
            using var entry = JsonDocument.Parse(raw);
            var view = entry.RootElement;
            if (!view.TryGetProperty("Turn", out var turn)) continue;
            views.Add(new {
                turn=turn.GetInt32(), unit=view.GetProperty("Unit").GetInt32(),
                map=view.GetProperty("Map").GetInt32(), x=view.GetProperty("X").GetInt32(),
                y=view.GetProperty("Y").GetInt32(), canFound=view.GetProperty("CanFound").GetBoolean(),
                visibleCities=view.GetProperty("VisibleCities").GetString(),
                order=JsonSerializer.Deserialize<string>(reader.ReadLine()!)
            });
        }
    }
    File.WriteAllText(Path.Combine(output, "player.json"), JsonSerializer.Serialize(new {seat, seed, views}));
    var result = new {rounds, steps, seconds=timer.Elapsed.TotalSeconds, exportSeconds=export.Elapsed.TotalSeconds,
        stop="round-limit", replay, outcome="unknown",
        cities=game.AllCities.Count(), units=game.AllCivilizations.Sum(c=>c.Units.Count)};
    File.WriteAllText(Path.Combine(output, "result.json"), JsonSerializer.Serialize(result));
    Console.Error.WriteLine(JsonSerializer.Serialize(result));
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
