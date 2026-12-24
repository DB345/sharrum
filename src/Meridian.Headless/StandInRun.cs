using System.Globalization;
using System.Text.Json;
using Meridian.Sim;
using Meridian.Sim.Content;

namespace Meridian.Headless;

/// <summary>Plays four scripted strategies from the recommended starts, prints a table and checks the balance questions.</summary>
public static class StandInRun
{
    public static int Run(ContentDatabase content, int years, IReadOnlyList<ulong> seeds, string? report, bool enforce)
    {
        var jobs = seeds.SelectMany(s => StandIns.Starts.SelectMany(n => StandIns.Strategies.Select(x => (Nation: n, Strategy: x, Seed: s)))).ToList();
        var raw = new StandInResult[jobs.Count];
        Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount },
            i => raw[i] = StandIns.Play(content, jobs[i].Nation, jobs[i].Strategy, jobs[i].Seed, years));
        var (results, checks) = StandIns.Judge(content, raw);
        Console.WriteLine($"Stand-in players: {years} years");
        Console.WriteLine("start seed strategy   outcome power  income  approval standing  gdp share start>middle>end  provinces  wars  war months  defaults");
        foreach (var r in results)
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{r.Nation}   {r.Seed,-4} {r.Strategy,-10} {r.Outcome,6:0.00} {r.Power,6:0.000} {r.Income,8:0} {r.Approval,8:0}% {r.Standing,8:0.00}   {r.GdpShareStart,7:P2} {r.GdpShareMiddle,7:P2} {r.GdpShareEnd,7:P2}   {r.ProvincesStart,3} > {r.ProvincesEnd,-4} {r.Wars,3} {r.WarMonths,6} {r.Defaults,8}{(r.Alive ? "" : "  fallen")}"));
        foreach (var c in checks) Console.WriteLine($"{(c.Pass ? "PASS" : "FAIL")} {c.Name}: {c.Detail}");
        if (report is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report))!);
            File.WriteAllText(report, JsonSerializer.Serialize(new { years, results, checks }, new JsonSerializerOptions { WriteIndented = true }));
        }
        return enforce && checks.Any(c => !c.Pass) ? 4 : 0;
    }
}
