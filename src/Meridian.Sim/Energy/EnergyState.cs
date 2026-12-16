namespace Meridian.Sim.Energy;

/// <summary>A power plant (or a block of them) under construction.</summary>
public sealed class PlantBuild
{
    public int Plant { get; set; }
    public double Gw { get; set; }
    /// <summary>Build cost per GW, fixed when started.</summary>
    public double Capex { get; set; }
    /// <summary>Months of work needed and done (public builds advance only in months they are paid for).</summary>
    public int Months { get; set; }
    public int Progress { get; set; }
    /// <summary>Paid by the state through the budget; private builds cost the budget nothing.</summary>
    public bool Public { get; set; }
    public int StartDay { get; set; }
    public double MonthlyCost => Public && Months > 0 ? Capex * Gw / Months : 0;
}

/// <summary>A nation's electricity: plants, demand, last month's dispatch, prices and policy.</summary>
public sealed class NationEnergy
{
    public double WinterDemand { get; set; }
    // Fleet (by plant type, energy.json order).
    public double[] Capacity { get; set; } = Array.Empty<double>();
    /// <summary>Average build cost per GW of the standing fleet (billions), for its capital charge.</summary>
    public double[] BookCapex { get; set; } = Array.Empty<double>();
    public List<PlantBuild> Construction { get; set; } = new();
    /// <summary>Peak over average load, set at the start so every nation's 1999 fleet just meets the target margin (never above energy.peak_factor).</summary>
    public double PeakFactor { get; set; } = 1.3;
    /// <summary>Hydro capacity the nation's rivers allow (GW).</summary>
    public double HydroPotential { get; set; }

    // Policy, set by the player or the AI.
    /// <summary>Preference by plant type: 0 = banned, 1 = neutral, 2 = strongly favoured (divides its cost when investors choose).</summary>
    public double[] Policy { get; set; } = Array.Empty<double>();
    /// <summary>Share of the electricity bill paid by the state.</summary>
    public double Subsidy { get; set; }
    /// <summary>The 1999 subsidy: stability counts changes from it.</summary>
    public double Subsidy1999 { get; set; }
    /// <summary>AI personality: appetite for clean power (0..1).</summary>
    public double Green { get; set; }

    // 1999 references.
    public double Demand1999 { get; set; }
    public double Gdp1999 { get; set; }
    /// <summary>Average cost of electricity in 1999 (billions per TWh); the price index is relative to it.</summary>
    public double Price1999 { get; set; }

    // Last month (annual rates).
    public double Demand { get; set; }
    public double[] Generation { get; set; } = Array.Empty<double>();
    public double Imports { get; set; }
    public double Exports { get; set; }
    /// <summary>Share of demand not served (energy shortfall plus peak blackouts).</summary>
    public double Shortfall { get; set; }
    /// <summary>Firm capacity over peak demand.</summary>
    public double Margin { get; set; }
    /// <summary>Average cost of supply (billions per TWh), including scarcity.</summary>
    public double Price { get; set; }
    /// <summary>What users pay after subsidy (billions per TWh).</summary>
    public double ConsumerPrice { get; set; }
    /// <summary>Cost of the last unit produced (billions per TWh): what a neighbour's power must beat.</summary>
    public double Marginal { get; set; }
    public double Emissions { get; set; }
    /// <summary>Fuel burned by power plants (units per year, by good); part of the world market's demand.</summary>
    public double[] FuelBurn { get; set; } = Array.Empty<double>();
    /// <summary>Share of generation from wind and solar.</summary>
    public double VariableShare { get; set; }
    public int BlackoutDay { get; set; }
    /// <summary>Last month's price per TWh by part: capital and upkeep, fuel, imports, export earnings (negative), scarcity premium.</summary>
    public double[] PriceParts { get; set; } = new double[5];

    public double TotalCapacity => Capacity.Sum();
}

/// <summary>A cross-border power line. Flow is A to B (negative = B to A), TWh per year.</summary>
public sealed class PowerLink
{
    public int A { get; set; }
    public int B { get; set; }
    public double Gw { get; set; }
    public bool Sea { get; set; }
    /// <summary>Capacity being added and the day it comes online (0 = none).</summary>
    public double BuildingGw { get; set; }
    public int DoneDay { get; set; }
    public double Flow { get; set; }
}

/// <summary>World electricity: power links, learning (GW built per plant type) and the fuel used per TWh.</summary>
public sealed class EnergyWorld
{
    /// <summary>Links sorted by (A, B), A &lt; B.</summary>
    public List<PowerLink> Links { get; set; } = new();
    /// <summary>GW built since 1999 by plant type (drives learning-curve cost declines).</summary>
    public double[] Built { get; set; } = Array.Empty<double>();
    /// <summary>Fuel units burned per TWh by plant type, calibrated so 1999 power demand for each fuel matches the market.</summary>
    public double[] FuelPerTwh { get; set; } = Array.Empty<double>();
}
