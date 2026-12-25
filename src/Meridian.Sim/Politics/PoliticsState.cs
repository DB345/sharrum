namespace Meridian.Sim.Politics;

/// <summary>A head of government. Names are generated from the nation's culture.</summary>
public sealed class LeaderState
{
    public string Name { get; set; } = "";
    public int BirthYear { get; set; }
    /// <summary>Trait indices (politics.json order).</summary>
    public List<int> Traits { get; set; } = new();
    /// <summary>The faction that put them in power (-1 = none).</summary>
    public int Faction { get; set; } = -1;
    public int StartDay { get; set; }
    /// <summary>Character and dream (leaders.json order, -1 = not given yet).</summary>
    public int Temperament { get; set; } = -1;
    public int Dream { get; set; } = -1;
    /// <summary>Election wins (democracies).</summary>
    public int Terms { get; set; }
}

/// <summary>One goal on the leader's agenda.</summary>
public sealed class AgendaGoal
{
    public int Goal { get; set; }
    /// <summary>The measured value when the goal was set (growth goals count from it).</summary>
    public double Baseline { get; set; }
    public int DeadlineDay { get; set; }
}

/// <summary>A domestic faction: how much it matters and how happy it is.</summary>
public sealed class FactionState
{
    public int Faction { get; set; }
    /// <summary>Share of political weight, 0..100 (all factions sum to 100).</summary>
    public double Influence { get; set; }
    /// <summary>0..100.</summary>
    public double Satisfaction { get; set; } = 50;
    /// <summary>Lasting effect of met or failed demands, added to the satisfaction target and fading over time.</summary>
    public double Mood { get; set; }
    /// <summary>Open demand (-1 = none), the value it is measured from and its deadline.</summary>
    public int Demand { get; set; } = -1;
    public double DemandBaseline { get; set; }
    public int DemandDeadline { get; set; }
    public int NextDemandDay { get; set; }
    /// <summary>The faction's party name (democracies) and its vote share at the last election.</summary>
    public string Party { get; set; } = "";
    public double VoteShare { get; set; }
    /// <summary>Corporate campaign money since the last election (weighs on the next vote).</summary>
    public double Funding { get; set; }
}

/// <summary>A temporary change to the AI's budget targets (from an accepted demand).</summary>
public sealed class PolicyOffset
{
    public string Kind { get; set; } = "";
    public double Amount { get; set; }
    public int UntilDay { get; set; }
}

/// <summary>Leader and demand effects on the AI's choices, rebuilt monthly by the politics system.</summary>
public sealed class AiBias
{
    public double Military { get; set; } = 1;
    public double Research { get; set; } = 1;
    public double Social { get; set; } = 1;
    public double Subsidy { get; set; } = 1;
    public double Agreements { get; set; } = 1;
    public double Green { get; set; } = 1;
    public double MilitaryOffset { get; set; }
    public double ResearchOffset { get; set; }
    public double SocialOffset { get; set; }
    public double DevelopmentOffset { get; set; }
    public double TaxOffset { get; set; }
    public double SubsidyOffset { get; set; }
}

/// <summary>A five-year plan target (one-party states).</summary>
public sealed class PlanItem
{
    public int Target { get; set; }
    public double Baseline { get; set; }
}

/// <summary>A nation's internal politics.</summary>
public sealed class NationPolitics
{
    public int Government { get; set; }
    public int EconomicModel { get; set; }
    /// <summary>The 1999 government and economic model: research, drift and output effects count relative to them.</summary>
    public int StartGovernment { get; set; }
    public int StartEconomy { get; set; }
    public string Culture { get; set; } = "";

    public double Legitimacy { get; set; } = 60;
    public double Approval { get; set; } = 50;
    /// <summary>Approval points from the last war won or lost, and from decisions the government left unanswered. Both fade.</summary>
    public double WarMood { get; set; }
    public double Drift { get; set; }
    /// <summary>0 = free press, 1 = guided, 2 = state-controlled.</summary>
    public int MediaControl { get; set; }
    /// <summary>0 = open, 1 = restricted, 2 = closed.</summary>
    public int ImmigrationPolicy { get; set; } = 1;
    /// <summary>Faction demand accepted: no new coal plants.</summary>
    public bool CoalBan { get; set; }
    /// <summary>Corporate lobbying this month by policy kind (military, research, social, subsidy, tax: AI budget offsets; green: a multiplier change).</summary>
    public SortedDictionary<string, double> Lobby { get; set; } = new(StringComparer.Ordinal);

    public LeaderState Leader { get; set; } = new();
    public List<AgendaGoal> Agenda { get; set; } = new();
    public List<FactionState> Factions { get; set; } = new();
    /// <summary>Index into <see cref="Factions"/> of the governing party (-1 = none) and its coalition partner (-1 = none).</summary>
    public int Ruling { get; set; } = -1;
    public int Partner { get; set; } = -1;
    public int NextElectionDay { get; set; }
    public int LastElectionDay { get; set; }
    public int Elections { get; set; }

    public List<PlanItem> Plan { get; set; } = new();
    public int PlanEndDay { get; set; }
    public int PlansMet { get; set; }
    public int PlansFailed { get; set; }

    public List<PolicyOffset> Offsets { get; set; } = new();
    public AiBias Bias { get; set; } = new();

    public int CoupCooldown { get; set; }
    /// <summary>Months left before a revolution or collapse can start to build against a new government.</summary>
    public int RegimeGrace { get; set; }
    /// <summary>Consecutive months with revolutionary conditions (low approval and stability).</summary>
    public int RevolutionMonths { get; set; }
    public int CollapseMonths { get; set; }
    public int MonthsSinceChange { get; set; }
    /// <summary>When a transitional government settles (0 = not transitional).</summary>
    public int TransitionEndDay { get; set; }
    public int LastReformYear { get; set; }
    public int LastIndependenceYear { get; set; }

    /// <summary>Share of the population born abroad (from migration).</summary>
    public double ImmigrantShare { get; set; }
    /// <summary>People who arrived and left last year.</summary>
    public double Immigrants { get; set; }
    public double Emigrants { get; set; }
}

/// <summary>A line in the world's political news.</summary>
public sealed class PoliticalEvent
{
    public int Day { get; set; }
    public int Nation { get; set; }
    /// <summary>election, coup, revolution, collapse, reform, settled, independence, death, rebellion.</summary>
    public string Kind { get; set; } = "";
    public string Text { get; set; } = "";
}

/// <summary>World politics: recent events and counters for the observer.</summary>
public sealed class PoliticsWorld
{
    /// <summary>Newest last, capped at politics.event_log.</summary>
    public List<PoliticalEvent> Events { get; set; } = new();
    /// <summary>Year of every change of government (coup, revolution, collapse, reform, settlement), in order.</summary>
    public List<int> ChangeYears { get; set; } = new();
    /// <summary>Year each new nation was born.</summary>
    public List<int> NewNationYears { get; set; } = new();
    public int Elections { get; set; }
    /// <summary>Elections that were held late (should stay 0).</summary>
    public int LateElections { get; set; }
    public int Coups { get; set; }
    public int Backslides { get; set; }
    public int Revolutions { get; set; }
    public int Collapses { get; set; }
    public int Reforms { get; set; }
}
