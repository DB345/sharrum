using System.Text.Json.Serialization;
using Meridian.Sim.Commands;
using Meridian.Sim.Core;
using Meridian.Sim.World;

namespace Meridian.Sim;

/// <summary>
/// The complete, saveable state of a campaign. Everything that affects future outcomes lives here,
/// and every collection is ordered (sorted dictionaries or lists sorted by ID) so hashing and iteration are stable.
/// </summary>
public sealed class GameState
{
    /// <summary>Version 1 saves need content-defined starting tiers once the map is available.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NeedsStrategicSetup { get; set; }

    public ulong Seed { get; set; }
    public Clock Clock { get; set; } = new();
    public IdAllocator Ids { get; set; } = new();

    [JsonIgnore]
    public Rng Rng { get; set; } = new(0);

    /// <summary>Serialized form of <see cref="Rng"/>.</summary>
    public RngState RngState
    {
        get => Rng.GetState();
        set => Rng = Rng.FromState(value);
    }

    /// <summary>Nations by id (index = id - 1).</summary>
    public List<NationState> Nations { get; set; } = new();

    /// <summary>Province ownership and control by id (index = id - 1).</summary>
    public List<ProvinceState> Provinces { get; set; } = new();

    public NationState Nation(int id) => Nations[id - 1];
    public ProvinceState Province(int id) => Provinces[id - 1];

    /// <summary>Generic named numbers (debug, tests and simple flags).</summary>
    public SortedDictionary<string, double> Variables { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Commands waiting to be applied at the start of the next tick, in sequence order.</summary>
    public List<QueuedCommand> PendingCommands { get; set; } = new();

    public long NextCommandSequence { get; set; } = 1;
    public long CommandsApplied { get; set; }
    public long CommandsRejected { get; set; }

    /// <summary>The nation the human plays (0 = observer). AI systems skip it.</summary>
    public Affairs.Statecraft Affairs { get; set; } = new();
    public Cabinet.CabinetState Cabinet { get; set; } = new();
    public int PlayerNation { get; set; }

    // Stable seat order. Connection secrets and readiness belong to the running host.
    public int[] HumanNations { get; set; } = [];
    public bool IsHuman(int id) => id > 0 && (id == PlayerNation || HumanNations.Contains(id));

    /// <summary>Bumped whenever economic figures change (monthly pulse, budget or investment commands); the UI rebuilds economy views on change.</summary>
    public long EconomyRevision { get; set; }

    /// <summary>World market: prices, agreements, closed chokepoints.</summary>
    public Trade.MarketState Market { get; set; } = new();

    /// <summary>Technology adoption, world projects and world flags.</summary>
    public Technology.TechWorld Tech { get; set; } = new();
    public EnvironmentModel.ClimateState Climate { get; set; } = new();
    /// <summary>What each age changes: places in orbit, quarrels over them and the century reviews.</summary>
    public Ages.AgeWorld Ages { get; set; } = new();
    public EnvironmentModel.CrisisWorld Crises { get; set; } = new();
    /// <summary>Power links, learning curves and fuel use per TWh.</summary>
    public Energy.EnergyWorld Energy { get; set; } = new();
    /// <summary>Political news and counters.</summary>
    public Politics.PoliticsWorld Politics { get; set; } = new();
    public Diplomacy.DiplomacyWorld Diplomacy { get; set; } = new();
    /// <summary>Armies, wars, battles, occupation and peace.</summary>
    public Military.MilitaryWorld Military { get; set; } = new();
    public Corporations.CorporationWorld Corporations { get; set; } = new();
    /// <summary>Industries, construction and industrial policy (Alpha 6.6).</summary>
    public Industry.IndustryWorld Industry { get; set; } = new();
    /// <summary>Military inventories, mobilization and war sustainability (Alpha 6.6).</summary>
    public Logistics.LogisticsWorld Logistics { get; set; } = new();
    /// <summary>Tax mix, central banks, inflation, currencies, debt ladders, the stabilization facility and loan offers (Alpha 6.6).</summary>
    public Finance.FinanceWorld Finance { get; set; } = new();
}
