using System.Text.Json.Serialization;

namespace Meridian.Sim.Technology;

/// <summary>How a nation got a technology (shown in its history and alerts).</summary>
public enum TechSource { Start, Research, License, Gift, Project, Espionage }

public sealed class TechEvent
{
    public int Tech { get; set; }
    public int Day { get; set; }
    public TechSource Source { get; set; }
    /// <summary>The other nation (licence seller or gift giver), else 0.</summary>
    public int Other { get; set; }
}

/// <summary>The summed effects of a nation's technologies and completed world projects.</summary>
public sealed class TechModifiers
{
    /// <summary>Output bonus by sector (agriculture, manufacturing, services, tech).</summary>
    public double[] Output { get; set; } = new double[4];
    public double Research { get; set; }
    public double Extraction { get; set; }
    public double Transition { get; set; }
    /// <summary>Demand reduction by good.</summary>
    public double[] Efficiency { get; set; } = Array.Empty<double>();
    public double Mortality { get; set; }
    public double Stability { get; set; }
    public double TaxEfficiency { get; set; }
    /// <summary>Military bonuses by kind (see <see cref="TechCatalog.MilitaryKinds"/>); read by the military phases.</summary>
    public double[] Military { get; set; } = Array.Empty<double>();
    public bool Automation { get; set; }
    /// <summary>Extra electricity demand (share of the GDP-driven demand).</summary>
    public double PowerDemand { get; set; }
    public double GridFlex { get; set; }
    public double Transmission { get; set; }
    /// <summary>Build cost reduction by power plant type (energy.json order).</summary>
    public double[] PlantCost { get; set; } = Array.Empty<double>();
    /// <summary>Power plant types this nation's techs allow (energy.json order).</summary>
    public bool[] PlantUnlocked { get; set; } = Array.Empty<bool>();

    public void Add(TechEffect e, double scale = 1)
    {
        double v = e.Value * scale;
        switch (e.Kind)
        {
            case EffectKind.Output: Output[e.Index] += v; break;
            case EffectKind.Research: Research += v; break;
            case EffectKind.Extraction: Extraction += v; break;
            case EffectKind.Transition: Transition += v; break;
            case EffectKind.Efficiency: if (e.Index < Efficiency.Length) Efficiency[e.Index] += v; break;
            case EffectKind.Mortality: Mortality += v; break;
            case EffectKind.Stability: Stability += v; break;
            case EffectKind.TaxEfficiency: TaxEfficiency += v; break;
            case EffectKind.Military: if (e.Index >= 0 && e.Index < Military.Length) Military[e.Index] += v; break;
            case EffectKind.UnlockAutomation: Automation = true; break;
            case EffectKind.PowerDemand: PowerDemand += v; break;
            case EffectKind.GridFlex: GridFlex += v; break;
            case EffectKind.Transmission: Transmission += v; break;
            case EffectKind.PlantCost: if (e.Index < PlantCost.Length) PlantCost[e.Index] += v; break;
            case EffectKind.UnlockPlant: if (e.Index < PlantUnlocked.Length) PlantUnlocked[e.Index] = true; break;
        }
    }
}

/// <summary>A nation's technology: what it knows, what it is researching and how its research is split.</summary>
public sealed class NationTech
{
    public bool NoClimateSolutions { get; set; }
    /// <summary>Known technologies by catalog index.</summary>
    public bool[] Known { get; set; } = Array.Empty<bool>();
    /// <summary>Research points banked toward the current target, per branch.</summary>
    public double[] Progress { get; set; } = Array.Empty<double>();
    /// <summary>Chosen target per branch (catalog index), or -1 to let the cheapest available tech be picked.</summary>
    public int[] Target { get; set; } = Array.Empty<int>();
    /// <summary>Share of research points going to each branch (sums to 1).</summary>
    public double[] Focus { get; set; } = Array.Empty<double>();
    /// <summary>Research points per year at the last pulse.</summary>
    public double ResearchPoints { get; set; }
    public int Era { get; set; }
    public int EraDay { get; set; }
    /// <summary>Recent acquisitions, newest last (capped).</summary>
    public List<TechEvent> Recent { get; set; } = new();
    /// <summary>The 1999 techs' modifiers: effects count relative to these, so the 1999 economy stays calibrated.</summary>
    public TechModifiers Start { get; set; } = new();

    // AI personality, rolled at game start.
    /// <summary>Preference per branch (multiplies the focus the AI gives it).</summary>
    public double[] Bias { get; set; } = Array.Empty<double>();
    /// <summary>0..1: how willing the AI is to gift technology.</summary>
    public double Generosity { get; set; }

    /// <summary>Current modifiers (techs plus completed projects). Derived; rebuilt on load and whenever a tech is learned.</summary>
    [JsonIgnore] public TechModifiers Effects { get; set; } = new();
    [JsonIgnore] public int KnownCount { get; set; }
    /// <summary>The Automated path in effect. Derived with <see cref="Effects"/>.</summary>
    [JsonIgnore] public Ideas.AutomatedPathDef Path { get; set; } = Ideas.AutomatedPathDef.None;
}

/// <summary>A world project being built or finished.</summary>
public sealed class WorldProjectState
{
    public int Project { get; set; }
    public int Founder { get; set; }
    /// <summary>Member nations, sorted.</summary>
    public List<int> Members { get; set; } = new();
    /// <summary>Billions paid in so far.</summary>
    public double Invested { get; set; }
    public int StartDay { get; set; }
    /// <summary>Billions paid in by member, the members paying extra to lead, and the leader once complete (0 = none).</summary>
    public SortedDictionary<int, double> Paid { get; set; } = new();
    public List<int> Pushing { get; set; } = new();
    public int Leader { get; set; }
    /// <summary>Day number of completion, or 0 while under way.</summary>
    public int CompletedDay { get; set; }
    public bool Completed => CompletedDay != 0;
}

/// <summary>World-level technology state: adoption shares, world projects and world flags.</summary>
public sealed class TechWorld
{
    /// <summary>Share of world GDP held by nations that know each tech (refreshed monthly; drives the catch-up discount).</summary>
    public double[] Adoption { get; set; } = Array.Empty<double>();
    /// <summary>World projects, in start order.</summary>
    public List<WorldProjectState> Projects { get; set; } = new();
    /// <summary>World flags set by completed projects, sorted (read by later systems such as climate and pandemics).</summary>
    public List<string> Flags { get; set; } = new();
    /// <summary>Year each era was first reached by any nation (0 = not yet), by era index.</summary>
    public int[] EraReached { get; set; } = Array.Empty<int>();
}
