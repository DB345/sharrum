using System.Collections.Immutable;
using Meridian.Sim.Commands;
using Meridian.Sim.Content;
using Meridian.Sim.Politics;
using Meridian.Sim.World;

namespace Meridian.Sim.Affairs;

/// <summary>Something a minister did for the player.</summary>
public sealed class DepartmentNote
{
    public int Day { get; set; }
    public string Department { get; set; } = "";
    public string Text { get; set; } = "";
}

/// <summary>The departments a player has handed to ministers, with the order each one follows.</summary>
public sealed class NationDepartments
{
    public SortedDictionary<string, string> Orders { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Newest last.</summary>
    public List<DepartmentNote> Log { get; set; } = new();
}

/// <summary>
/// Ministers who run a department for a player. They use the same decisions as AI nations, bent by one order:
/// "balanced", "save" (spend nothing new) or "war" (secure supplies and arms, accept a thinner cash reserve).
/// AI nations always run every department on "balanced".
/// </summary>
public static class Departments
{
    public const string Trade = "trade", Energy = "energy", Industry = "industry", Navy = "navy";
    public static readonly ImmutableArray<(string Id, string Name, string Duty)> All = ImmutableArray.Create(
        (Trade, "Trade", "Signs and replaces trade agreements and opens mines for goods we lack."),
        (Energy, "Energy", "Sets power subsidies and plant policy, orders public plants and links to neighbours."),
        (Industry, "Industry", "Sets industrial policy and orders the plants we need most."),
        (Navy, "Navy", "Builds ships within the military budget, moves fleets, guards trade routes and blockades enemies."));
    public static readonly ImmutableArray<(string Id, string Name, string Meaning)> Instructions = ImmutableArray.Create(
        ("balanced", "Balanced", "Spend on what we need while keeping a normal cash reserve."),
        ("save", "Save money", "Start nothing that costs the treasury."),
        ("war", "Prepare for war", "Put strategic goods, arms, spare power and warships first, with a smaller cash reserve."));

    /// <summary>Whether the AI decides this department: always for AI nations, on request for players.</summary>
    public static bool Runs(GameState s, NationState n, string department)
        => n.Exists && (!s.IsHuman(n.Id) || n.Departments.Orders.ContainsKey(department));

    public static bool Saving(NationState n, string department) => n.Departments.Orders.GetValueOrDefault(department) == "save";
    public static bool Arming(NationState n, string department) => n.Departments.Orders.GetValueOrDefault(department) == "war";

    /// <summary>The share of the usual cash reserve this department keeps.</summary>
    public static double Reserve(Simulation sim, NationState n, string department)
        => Arming(n, department) ? DepartmentParams.For(sim.Content).WarReserve : 1;

    public static DepartmentLine[] Lines(NationState n) => All.Select(d => new DepartmentLine(d.Id, d.Name, d.Duty,
        n.Departments.Orders.GetValueOrDefault(d.Id, ""),
        n.Departments.Log.Where(x => x.Department == d.Id).Reverse().Take(3)
            .Select(x => $"{Core.GameDate.FromDayNumber(x.Day)}  {x.Text}").ToImmutableArray())).ToArray();

    /// <summary>Records an act for the player to read. AI nations keep no log.</summary>
    public static void Note(Simulation sim, NationState n, string department, string text)
    {
        if (!sim.State.IsHuman(n.Id) || !n.Departments.Orders.ContainsKey(department)) return;
        var log = n.Departments.Log;
        log.Add(new DepartmentNote { Day = sim.State.Clock.Date.DayNumber, Department = department, Text = text });
        int max = DepartmentParams.For(sim.Content).Notes;
        if (log.Count(x => x.Department == department) > max) log.RemoveAt(log.FindIndex(x => x.Department == department));
    }
}

public sealed record DepartmentParams(double SaveSubsidy, double WarReserve, double WarStrategic, double WarMargin, double WarNavy, int Notes)
{
    private static readonly Core.WeakCache<ContentDatabase, DepartmentParams> Cache = new();
    public static DepartmentParams For(ContentDatabase content) => Cache.Get(content, c =>
    {
        double D(string k) => c.Defines.GetDouble("departments." + k);
        return new(D("save_subsidy"), D("war_reserve"), D("war_strategic"), D("war_margin"), D("war_navy"), c.Defines.GetInt("departments.notes"));
    });
}

/// <summary>Hands a department to its minister with an order, or takes it back (empty order).</summary>
[CommandType("affairs.set_department")]
public sealed class SetDepartmentCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Department { get; set; } = "";
    public string Order { get; set; } = "";

    public string? Validate(Simulation sim)
    {
        if (PoliticsCommands.Nation(sim, Nation) is { } problem) return problem;
        if (!Departments.All.Any(x => x.Id == Department)) return "No such department.";
        if (Order != "" && !Departments.Instructions.Any(x => x.Id == Order)) return "No such order.";
        return sim.State.Nation(Nation).Departments.Orders.GetValueOrDefault(Department, "") == Order ? "Nothing would change." : null;
    }

    public void Apply(Simulation sim)
    {
        var orders = sim.State.Nation(Nation).Departments.Orders;
        if (Order == "") orders.Remove(Department); else orders[Department] = Order;
        sim.State.Affairs.Revision++;
    }
}

public sealed record DepartmentLine(string Id, string Name, string Duty, string Order, ImmutableArray<string> Notes);
