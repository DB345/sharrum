namespace Meridian.Sim.Trade;

/// <summary>A deposit being worked in a province. Its potential is static content (<see cref="DepositDef"/>).</summary>
public sealed class DepositState
{
    /// <summary>Good index (content order of resources.json).</summary>
    public int Good { get; set; }
    /// <summary>Units per year the deposit can produce now.</summary>
    public double Capacity { get; set; }
}

/// <summary>A trade agreement between two nations (A &lt; B). Partners get first call on each other's surpluses and pay no spot premium.</summary>
public sealed class TradeAgreement
{
    public int A { get; set; }
    public int B { get; set; }
    /// <summary>Day number the agreement was signed.</summary>
    public int Since { get; set; }

    public bool Involves(int n) => A == n || B == n;
    public int Other(int n) => A == n ? B : A;
}

/// <summary>Trade with one partner over the last month, billions per year.</summary>
public sealed class TradePartner
{
    public int Nation { get; set; }
    public double Exports { get; set; }
    public double Imports { get; set; }
    public double Total => Exports + Imports;
}

/// <summary>World market state: prices, world totals, agreements, closed chokepoints and the 1999 normalisers.</summary>
public sealed class MarketState
{
    /// <summary>Base (1999) price per good, billions per unit, copied from content at game start.</summary>
    public double[] BasePrice { get; set; } = Array.Empty<double>();
    /// <summary>Price per good, billions per unit.</summary>
    public double[] Price { get; set; } = Array.Empty<double>();
    /// <summary>World capacity offered last month, units per year.</summary>
    public double[] Supply { get; set; } = Array.Empty<double>();
    /// <summary>World demand last month at last month's price.</summary>
    public double[] Demand { get; set; } = Array.Empty<double>();
    /// <summary>Units that crossed a border last month.</summary>
    public double[] Traded { get; set; } = Array.Empty<double>();
    /// <summary>Demand that could not be met last month.</summary>
    public double[] Unmet { get; set; } = Array.Empty<double>();

    /// <summary>1999 world final demand per good (units), the calibration of demand.</summary>
    public double[] FinalDemand1999 { get; set; } = Array.Empty<double>();
    /// <summary>1999 world totals per good and user (index good * users + user): sector output, military spending, household index.</summary>
    public double[] UserTotals1999 { get; set; } = Array.Empty<double>();
    /// <summary>1999 world production basis per good for goods made from development (units per basis unit).</summary>
    public double[] ProductionScale { get; set; } = Array.Empty<double>();
    /// <summary>
    /// Long-run demand adaptation per good (natural log, 0 at start): falls while a good stays dear (substitutes,
    /// recycling, thrifty designs) and recovers slowly once it is cheap again. Multiplies all demand for the good.
    /// </summary>
    public double[] Adaptation { get; set; } = Array.Empty<double>();
    /// <summary>Known potential relative to 1999 surveys (grows with discoveries).</summary>
    public double PotentialFactor { get; set; } = 1;

    public List<TradeAgreement> Agreements { get; set; } = new();
    /// <summary>Chokepoint ids closed to shipping (blockades), sorted.</summary>
    public List<string> ClosedChokepoints { get; set; } = new();
    /// <summary>Trade value through each chokepoint last month (index = map chokepoint order), billions per year.</summary>
    public double[] ChokepointTraffic { get; set; } = Array.Empty<double>();
}

/// <summary>A nation's position in the world market, as of the last monthly pulse. Arrays are indexed by good.</summary>
public sealed class NationTrade
{
    public double[] Capacity { get; set; } = Array.Empty<double>();
    /// <summary>Capacity multiplier for goods made from development (food, steel, ...), driven by prices.</summary>
    public double[] CapacityFactor { get; set; } = Array.Empty<double>();
    /// <summary>Output used at home or sold.</summary>
    public double[] Production { get; set; } = Array.Empty<double>();
    public double[] Demand { get; set; } = Array.Empty<double>();
    public double[] Imports { get; set; } = Array.Empty<double>();
    public double[] Exports { get; set; } = Array.Empty<double>();
    /// <summary>Imports that came through trade agreements.</summary>
    public double[] AgreementImports { get; set; } = Array.Empty<double>();
    /// <summary>Share of demand that was not met (0..1).</summary>
    public double[] Shortage { get; set; } = Array.Empty<double>();
    /// <summary>Share of capacity used.</summary>
    public double[] Utilization { get; set; } = Array.Empty<double>();
    /// <summary>The nation that supplied the most imports of each good (0 = none) and its share of demand.</summary>
    public int[] TopSupplier { get; set; } = Array.Empty<int>();
    public double[] TopSupplierShare { get; set; } = Array.Empty<double>();
    /// <summary>Share of demand supplied by rivals.</summary>
    public double[] RivalShare { get; set; } = Array.Empty<double>();

    // Money, billions per year.
    /// <summary>Extraction valued at base prices (the resources sector of GDP).</summary>
    public double ResourceOutput { get; set; }
    /// <summary>Extraction valued at market prices (royalties are taken from this).</summary>
    public double ResourceSales { get; set; }
    /// <summary>Gain (or loss) from prices above base on net exports.</summary>
    public double TermsOfTrade { get; set; }
    /// <summary>Spot premiums and transport paid on imports.</summary>
    public double ImportCosts { get; set; }
    public double ExportValue { get; set; }
    public double ImportValue { get; set; }

    /// <summary>Output lost to shortages, by user (index = <see cref="GoodUser"/>; 0..max).</summary>
    public double[] Penalty { get; set; } = Array.Empty<double>();
    /// <summary>Stability change from shortages (food).</summary>
    public double ShortageStability { get; set; }

    /// <summary>Largest partners by trade value.</summary>
    public List<TradePartner> Partners { get; set; } = new();
    /// <summary>Share of this nation's trade value that passed each chokepoint (index = map chokepoint order).</summary>
    public double[] ChokepointExposure { get; set; } = Array.Empty<double>();
    public int AiMonthsSinceDecision { get; set; }

    public double MilitaryReadiness => Penalty.Length > (int)GoodUser.Military ? 1 - Penalty[(int)GoodUser.Military] : 1;
    /// <summary>Exports plus imports as a share of GDP.</summary>
    public double Openness(double gdp) => gdp > 0 ? (ExportValue + ImportValue) / gdp : 0;

    public void Resize(int goods, int users, int chokepoints)
    {
        double[] R(double[] a, int n, double fill = 0)
        {
            if (a.Length == n) return a;
            var b = new double[n];
            Array.Fill(b, fill);
            Array.Copy(a, b, Math.Min(a.Length, n));
            return b;
        }
        Capacity = R(Capacity, goods);
        CapacityFactor = R(CapacityFactor, goods, 1);
        Production = R(Production, goods);
        Demand = R(Demand, goods);
        Imports = R(Imports, goods);
        Exports = R(Exports, goods);
        AgreementImports = R(AgreementImports, goods);
        Shortage = R(Shortage, goods);
        Utilization = R(Utilization, goods, 1);
        if (TopSupplier.Length != goods) TopSupplier = new int[goods];
        TopSupplierShare = R(TopSupplierShare, goods);
        RivalShare = R(RivalShare, goods);
        Penalty = R(Penalty, users);
        ChokepointExposure = R(ChokepointExposure, chokepoints);
    }
}
