using System.Runtime.CompilerServices;
using System.Text.Json;
using Meridian.Sim.Content;
using Meridian.Sim.Commands;
using Meridian.Sim.Map;

namespace Meridian.Sim.Politics;

public sealed record FormationOption(string Id, string Name, string Requirements, bool Ready);

[CommandType("politics.form_nation")]
public sealed class FormNationCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Formation { get; set; } = "";

    private sealed record Rule(string Id, string Name, string Adjective, string[] Founders,
        string[] Regions, string Color, string Pattern, string Emblem, string[] Colors);

    private sealed record Region(CountryDef Country, int[] Provinces, int Minimum);
    private sealed record Decision(Rule Rule, Region[] Regions, int Percent);
    private static readonly ConditionalWeakTable<ContentDatabase, Dictionary<int, Decision>> Cache = new();

    private static Dictionary<int, Decision> Compile(ContentDatabase content)
    {
        var decisions = new Dictionary<int, Decision>();
        if (!content.Documents.TryGetValue("formations.json", out var doc)) return decisions;
        var map = Simulation.MapFor(content);
        var countries = map.Countries.ToDictionary(c => c.RealRef);
        var ids = new HashSet<string>();
        var names = map.Countries.Select(c => c.Name).ToHashSet();
        int percent = doc.GetProperty("requiredPercent").GetInt32();
        foreach (var rule in doc.GetProperty("rules").Deserialize<Rule[]>()!)
        {
            if (!ids.Add(rule.Id) || !names.Add(rule.Name) || rule.Founders.Except(rule.Regions).Any())
                throw new InvalidDataException($"Invalid formation {rule.Id}.");
            var regions = rule.Regions.Select(key =>
            {
                var c = countries[key];
                var provinces = map.Provinces.Where(p => p.StartOwner == c.Id).Select(p => p.Id).ToArray();
                return new Region(c, provinces, (percent * provinces.Length + 99) / 100);
            }).ToArray();
            var decision = new Decision(rule, regions, percent);
            foreach (string key in rule.Founders) decisions.Add(countries[key].Id, decision);
        }
        return decisions;
    }

    private static Decision? Find(Simulation sim, int nation)
    {
        if (nation <= 0 || nation > sim.State.Nations.Count) return null;
        var n = sim.State.Nation(nation);
        if (!n.Exists || !Cache.GetValue(sim.Content, Compile).TryGetValue(n.StartCountry, out var d)
            || n.Name != sim.Map.Country(n.StartCountry).Name) return null;
        return d;
    }

    private static bool Held(Simulation sim, int nation, int id)
    {
        var p = sim.State.Province(id);
        return p.Owner == nation && p.Controller == nation;
    }

    public static FormationOption? Option(Simulation sim, int nation)
    {
        if (Find(sim, nation) is not { } d ||
            sim.State.Nations.Any(n => n.Exists && n.Name == d.Rule.Name)) return null;
        bool ready = true;
        var lines = new List<string> { $"Own and control each 1999 capital and {d.Percent}% of each region." };
        foreach (var region in d.Regions)
        {
            var country = region.Country;
            int held = region.Provinces.Count(id => Held(sim, nation, id));
            bool capital = Held(sim, nation, country.Capital);
            ready &= capital && held >= region.Minimum;
            lines.Add($"{country.Name}   {held} held / {region.Minimum} needed   ·   {sim.Map.Province(country.Capital).Name} {(capital ? "held" : "needed")}");
        }
        return new(d.Rule.Id, d.Rule.Name, string.Join("\n", lines), ready);
    }

    internal static void ConsiderAi(Simulation sim, int nation)
    {
        if (sim.State.IsHuman(nation) || Find(sim, nation) is not { } d) return;
        foreach (var r in d.Regions)
            if (!Held(sim, nation, r.Country.Capital)) return;
        var command = new FormNationCommand { Nation = nation, Formation = d.Rule.Id };
        if (command.Validate(sim) == null) command.Apply(sim);
    }

    public string? Validate(Simulation sim)
    {
        var option = Option(sim, Nation);
        if (option == null || option.Id != Formation) return "This formation is unavailable.";
        return option.Ready ? null : "Territorial requirements are not met.";
    }

    public void Apply(Simulation sim)
    {
        var rule = Find(sim, Nation)!.Rule;
        var n = sim.State.Nation(Nation);
        n.Name = rule.Name;
        n.Adjective = rule.Adjective;
        n.Color = rule.Color;
        n.Flag = new FlagDef { Pattern = rule.Pattern, Colors = rule.Colors, Emblem = rule.Emblem, EmblemColor = "#ffdf83" };
        Ideas.NationalIdeas.OnFormation(sim, n, rule.Id);
    }
}
