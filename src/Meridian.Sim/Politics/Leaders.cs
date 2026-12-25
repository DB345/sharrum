using System.Text.Json;
using Meridian.Sim.Content;
using Meridian.Sim.Core;
using Meridian.Sim.World;

namespace Meridian.Sim.Politics;

/// <summary>A leader's character. <paramref name="War"/> multiplies the AI's chance of starting a war; <paramref name="Pull"/> weighs themes of ambitions and focuses.</summary>
public sealed record TemperamentDef(int Index, string Id, string Name, double War, bool Grasping, IReadOnlyDictionary<string, double> Pull, string Description);

/// <summary>What a leader most wants to be remembered for.</summary>
public sealed record DreamDef(int Index, string Id, string Name, string Theme, string Text);

/// <summary>content/leaders.json.</summary>
public sealed class LeaderCatalog
{
    public sealed record RulesJson(double DreamPull, double DreamLegitimacy, double DreamApproval, double VengefulWar, double DreamWar);
    private sealed record TemperamentJson(string Id, string Name, double War, bool Grasping, Dictionary<string, double> Pull, string Description);
    private sealed record DreamJson(string Id, string Name, string Theme, string Text);
    private sealed record FileJson(RulesJson Rules, TemperamentJson[] Temperaments, DreamJson[] Dreams);

    public RulesJson Rules { get; }
    public IReadOnlyList<TemperamentDef> Temperaments { get; }
    public IReadOnlyList<DreamDef> Dreams { get; }

    private static readonly WeakCache<ContentDatabase, LeaderCatalog> Cache = new();
    public static LeaderCatalog For(ContentDatabase content) => Cache.Get(content, c => new LeaderCatalog(c));

    private LeaderCatalog(ContentDatabase content)
    {
        if (!content.Documents.TryGetValue("leaders.json", out var doc))
        {
            (Rules, Temperaments, Dreams) = (new(1, 0, 0, 1, 1), [], []);
            return;
        }
        var f = doc.Deserialize<FileJson>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Rules = f.Rules;
        Temperaments = f.Temperaments.Select((t, i) => new TemperamentDef(i, t.Id, t.Name, t.War, t.Grasping, t.Pull, t.Description)).ToList();
        Dreams = f.Dreams.Select((d, i) => new DreamDef(i, d.Id, d.Name, d.Theme, d.Text)).ToList();
        if (Temperaments.Select(t => t.Id).Distinct().Count() != Temperaments.Count || Dreams.Select(d => d.Id).Distinct().Count() != Dreams.Count)
            throw new ContentValidationException([new("leaders.json", "", "Duplicate id.")]);
    }
}

/// <summary>How the person in charge bends what a nation does (docs/LEADERS.md).</summary>
public static class Leaders
{
    public static TemperamentDef? Temperament(LeaderCatalog c, LeaderState l) => l.Temperament >= 0 && l.Temperament < c.Temperaments.Count ? c.Temperaments[l.Temperament] : null;
    public static DreamDef? Dream(LeaderCatalog c, LeaderState l) => l.Dream >= 0 && l.Dream < c.Dreams.Count ? c.Dreams[l.Dream] : null;

    /// <summary>Gives a leader a character. Hawks do not dream of peace, nor doves of empire.</summary>
    public static void Shape(Simulation sim, LeaderState l, Rng rng)
    {
        var c = LeaderCatalog.For(sim.Content);
        if (c.Temperaments.Count == 0 || c.Dreams.Count == 0) return;
        var pc = PoliticsCatalog.For(sim.Content);
        bool hawk = l.Traits.Any(t => pc.Traits[t].Id == "hawk"), dove = l.Traits.Any(t => pc.Traits[t].Id == "dove");
        bool Suits(double war) => (!hawk || war >= 0.8) && (!dove || war <= 1);
        var able = c.Temperaments.Where(t => Suits(t.War)).ToList();
        l.Temperament = able[rng.NextInt(able.Count)].Index;
        double Weight(DreamDef d) => hawk && d.Theme == "power" ? 3 : dove && d.Theme == "power" ? 0 : hawk && d.Id == "peacemaker" ? 0 : c.Temperaments[l.Temperament].Pull.GetValueOrDefault(d.Theme, 1);
        double roll = rng.NextDouble() * c.Dreams.Sum(Weight);
        foreach (var d in c.Dreams)
        {
            l.Dream = d.Index;
            if ((roll -= Weight(d)) < 0) break;
        }
    }

    /// <summary>How strongly the leader leans to a theme: economy, people, world or power.</summary>
    public static double Pull(Simulation sim, NationState n, string theme)
    {
        var c = LeaderCatalog.For(sim.Content);
        var l = n.Politics.Leader;
        return (Temperament(c, l)?.Pull.GetValueOrDefault(theme, 1) ?? 1) * (Dream(c, l)?.Theme == theme ? c.Rules.DreamPull : 1);
    }

    /// <summary>How the leader's character changes the chance of war with a target.</summary>
    public static double War(Simulation sim, NationState n, int target)
    {
        var c = LeaderCatalog.For(sim.Content);
        var l = n.Politics.Leader;
        if (Temperament(c, l) is not { } t) return 1;
        double f = t.War;
        if (Dream(c, l)?.Id == "empire") f *= c.Rules.DreamWar;
        if (t.Id == "vengeful" && (Diplomacy.DiplomacyModel.MilitaryRivals(sim.State, n.Id, target) || Military.MilitaryModel.Claims(sim.State, n.Id, target).Count > 0)) f *= c.Rules.VengefulWar;
        return f;
    }

    public static bool Grasping(Simulation sim, NationState n)
        => Temperament(LeaderCatalog.For(sim.Content), n.Politics.Leader)?.Grasping == true
            || PoliticsModel.Traits(PoliticsCatalog.For(sim.Content), n.Politics).Any(t => t.Id == "hawk");

    /// <summary>Something the leader dreams of was achieved: people see a government that keeps its word.</summary>
    public static void Fulfil(Simulation sim, NationState n, string theme)
    {
        var c = LeaderCatalog.For(sim.Content);
        if (Dream(c, n.Politics.Leader)?.Theme != theme) return;
        n.Politics.Legitimacy = Math.Min(100, n.Politics.Legitimacy + c.Rules.DreamLegitimacy);
        n.Politics.Approval = Math.Min(100, n.Politics.Approval + c.Rules.DreamApproval);
    }
}
