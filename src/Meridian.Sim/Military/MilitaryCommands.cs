using Meridian.Sim.Commands;
using Meridian.Sim.Politics;

namespace Meridian.Sim.Military;

internal static class MilChecks
{
    public static string? OwnArmy(Simulation sim, int nation, int army, out ArmyState? a)
    {
        a = MilitaryModel.Army(sim.State, army);
        if (PoliticsCommands.Nation(sim, nation) is { } e) return e;
        if (a is null) return "No such army.";
        return a.Owner == nation ? null : "Not our army.";
    }
}

/// <summary>Trains new units; they join the army at the capital when ready.</summary>
[CommandType("military.recruit")]
public sealed class RecruitCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Type { get; set; } = "infantry";
    public int Count { get; set; } = 1;

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation)
        ?? MilitaryActions.RecruitProblem(sim, Nation, MilitaryCatalog.For(sim.Content).Unit(Type), Count);

    public void Apply(Simulation sim) => MilitaryActions.Recruit(sim, Nation, MilitaryCatalog.For(sim.Content).Unit(Type), Count);
}

/// <summary>Orders an army to walk to a province.</summary>
[CommandType("military.move")]
public sealed class MoveArmyCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Army { get; set; }
    public int Province { get; set; }

    public string? Validate(Simulation sim) => MilChecks.OwnArmy(sim, Nation, Army, out var a)
        ?? (a!.Guard ? "Contractors on guard duty hold their post." : null) ?? MilitaryActions.MoveProblem(sim, a!, Province);

    public void Apply(Simulation sim)
    {
        var a = MilitaryModel.Army(sim.State, Army)!;
        if(sim.State.Affairs.Governments.TryGetValue(Nation,out var m) && m.Forces.Remove(Army))
        {
            if(m.Forces.Count==0){m.Objectives.Clear();m.OrderReport="Manual command";}
            sim.State.Affairs.Revision++;
        }
        foreach (var f in sim.State.Military.Fronts) f.Armies.Remove(Army);
        MilitaryActions.Move(sim, a, Province);
        a.Objective = 0;
    }
}

/// <summary>Orders ships to be built; they join the fleet at home when ready.</summary>
[CommandType("military.build_ship")]
public sealed class BuildShipCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Type { get; set; } = "destroyer";
    public int Count { get; set; } = 1;

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation)
        ?? Naval.BuildProblem(sim, Nation, MilitaryCatalog.For(sim.Content).Ship(Type), Count);

    public void Apply(Simulation sim) => Naval.Build(sim, Nation, MilitaryCatalog.For(sim.Content).Ship(Type), Count);
}

/// <summary>Orders a fleet to sail to a sea zone (where it blockades enemy ports and fights enemy fleets).</summary>
[CommandType("military.move_fleet")]
public sealed class MoveFleetCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Fleet { get; set; }
    public int Zone { get; set; }

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? Naval.MoveProblem(sim, Nation, Fleet, Zone);

    public void Apply(Simulation sim) => Naval.Move(sim, Naval.Fleet(sim.State, Fleet)!, Zone);
}

/// <summary>Splits a fleet in two (every other ship leaves).</summary>
[CommandType("military.split_fleet")]
public sealed class SplitFleetCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Fleet { get; set; }

    public string? Validate(Simulation sim)
    {
        if (PoliticsCommands.Nation(sim, Nation) is { } e) return e;
        var f = Naval.Fleet(sim.State, Fleet);
        if (f is null || f.Owner != Nation) return "Not our fleet.";
        return f.Ships.Count < 2 ? "Too few ships to split." : f.Retreating ? "The fleet is retreating." : null;
    }

    public void Apply(Simulation sim) => Naval.Split(sim, Naval.Fleet(sim.State, Fleet)!);
}

/// <summary>Merges every other fleet of ours on station in the same zone into this one.</summary>
[CommandType("military.merge_fleets")]
public sealed class MergeFleetsCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Fleet { get; set; }

    public string? Validate(Simulation sim)
    {
        if (PoliticsCommands.Nation(sim, Nation) is { } e) return e;
        var f = Naval.Fleet(sim.State, Fleet);
        if (f is null || f.Owner != Nation) return "Not our fleet.";
        return Naval.MergeCandidates(sim.State, f).Count == 0 ? "No other fleet of ours is on station here." : null;
    }

    public void Apply(Simulation sim) => Naval.Merge(sim, Naval.Fleet(sim.State, Fleet)!);
}

/// <summary>Orders aircraft squadrons to be built; they join a wing at the capital when ready.</summary>
[CommandType("military.build_air")]
public sealed class BuildAirCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Type { get; set; } = "fighter";
    public int Count { get; set; } = 1;

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation)
        ?? Air.BuildProblem(sim, Nation, MilitaryCatalog.For(sim.Content).AirType(Type), Count);

    public void Apply(Simulation sim) => Air.Build(sim, Nation, MilitaryCatalog.For(sim.Content).AirType(Type), Count);
}

/// <summary>Sends an air wing on a mission over an air region (rebasing it within range if needed), or stands it down ("none").</summary>
[CommandType("military.air_mission")]
public sealed class AirMissionCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Wing { get; set; }
    public string Mission { get; set; } = "none";
    public int Region { get; set; }

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? Air.MissionProblem(sim, Nation, Wing, Mission, Region);

    public void Apply(Simulation sim) => Air.Assign(sim, Air.Wing(sim.State, Wing)!, Mission, Region);
}

/// <summary>Drones fly with an army: strikes in its battles and a little cover against enemy aircraft.</summary>
[CommandType("military.attach_drones")]
public sealed class AttachDronesCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Wing { get; set; }
    public int Army { get; set; }

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? Air.AttachProblem(sim, Nation, Wing, Army);

    public void Apply(Simulation sim) => Air.Attach(sim, Air.Wing(sim.State, Wing)!, MilitaryModel.Army(sim.State, Army)!);
}

/// <summary>Disbands an air wing (no refund).</summary>
[CommandType("military.disband_wing")]
public sealed class DisbandWingCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Wing { get; set; }

    public string? Validate(Simulation sim)
    {
        if (PoliticsCommands.Nation(sim, Nation) is { } e) return e;
        var w = Air.Wing(sim.State, Wing);
        return w is null || w.Owner != Nation ? "Not our air wing." : null;
    }

    public void Apply(Simulation sim) => Air.RemoveWing(sim, Air.Wing(sim.State, Wing)!);
}

/// <summary>Splits an army in two (every other unit leaves).</summary>
[CommandType("military.split")]
public sealed class SplitArmyCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Army { get; set; }

    public string? Validate(Simulation sim)
    {
        if (MilChecks.OwnArmy(sim, Nation, Army, out var a) is { } e) return e;
        if (a!.Contractor != 0) return "Contractors stay together.";
        if (a.Units.Count < 2) return "Too few units to split.";
        if (a.AtSea) return "The army is at sea.";
        return MilitaryActions.InBattle(sim.State, Army) ? "The army is in battle." : null;
    }

    public void Apply(Simulation sim) => MilitaryActions.Split(sim, MilitaryModel.Army(sim.State, Army)!);
}

/// <summary>Merges another army standing in the same province into this one.</summary>
[CommandType("military.merge")]
public sealed class MergeArmiesCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Army { get; set; }
    public int Other { get; set; }

    public string? Validate(Simulation sim)
    {
        if (MilChecks.OwnArmy(sim, Nation, Army, out var a) is { } e) return e;
        if (MilChecks.OwnArmy(sim, Nation, Other, out var b) is { } e2) return e2;
        if (Army == Other) return "Same army.";
        if (a!.Contractor != 0 || b!.Contractor != 0) return "Contractors do not merge with other armies.";
        if (a!.Location != b!.Location) return "The armies are not in the same province.";
        if (a.AtSea || b.AtSea) return "An army is at sea.";
        return MilitaryActions.InBattle(sim.State, Army) || MilitaryActions.InBattle(sim.State, Other) ? "An army is in battle." : null;
    }

    public void Apply(Simulation sim) => MilitaryActions.Merge(sim, MilitaryModel.Army(sim.State, Army)!, MilitaryModel.Army(sim.State, Other)!);
}

/// <summary>Disbands an army; its men return to the manpower pool.</summary>
[CommandType("military.disband")]
public sealed class DisbandArmyCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Army { get; set; }

    public string? Validate(Simulation sim) => MilChecks.OwnArmy(sim, Nation, Army, out var a)
        ?? (a!.Contractor != 0 ? "Contractors leave when their contract ends (Corporations panel)." : null)
        ?? (MilitaryActions.InBattle(sim.State, Army) ? "The army is in battle." : null);

    public void Apply(Simulation sim) => MilitaryActions.DisbandArmy(sim, MilitaryModel.Army(sim.State, Army)!);
}

/// <summary>Hires a general (General 0) or puts one in command of an army.</summary>
[CommandType("military.general")]
public sealed class GeneralCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Army { get; set; }
    public int General { get; set; }

    public string? Validate(Simulation sim)
    {
        if (MilChecks.OwnArmy(sim, Nation, Army, out _) is { } e) return e;
        if (General == 0) return MilitaryActions.HireProblem(sim, Nation);
        var g = MilitaryModel.General(sim.State, General);
        return g is null || g.Owner != Nation ? "Not our general." : null;
    }

    public void Apply(Simulation sim)
    {
        var a = MilitaryModel.Army(sim.State, Army)!;
        int id = General == 0 ? MilitaryActions.HireGeneral(sim, Nation, sim.State.Rng).Id : General;
        MilitaryActions.Assign(sim.State, a, id);
    }
}

/// <summary>Declares war with a casus belli (claim, rival, council or none).</summary>
[CommandType("military.declare_war")]
public sealed class DeclareWarCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }
    public string Cb { get; set; } = "none";

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? MilitaryModel.WarProblem(sim, Nation, Target, Cb);

    public void Apply(Simulation sim) => MilitaryActions.DeclareWar(sim, Nation, Target, Cb);
}

/// <summary>Offers peace terms to the other war leader; an AI answers at once.</summary>
[CommandType("military.offer_peace")]
public sealed class OfferPeaceCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int War { get; set; }
    public List<PeaceTerm> Terms { get; set; } = new();

    public string? Validate(Simulation sim)
    {
        if (PoliticsCommands.Nation(sim, Nation) is { } e) return e;
        var w = MilitaryModel.War(sim.State, War);
        if (w is null) return "No such war.";
        return MilitaryModel.TermsProblem(sim, w, Nation, Terms);
    }

    public void Apply(Simulation sim)
    {
        var s = sim.State;
        var w = MilitaryModel.War(s, War)!;
        int other = Nation == w.AttackerLeader ? w.DefenderLeader : w.AttackerLeader;
        if (MilitaryModel.PeaceAcceptance(sim, w, Nation, Terms).Accept) MilitaryActions.MakePeace(sim, w, Nation, Terms);
        else
        {
            MilitaryActions.Log(sim, "refused", other, Nation, $"{s.Nation(other).Name} refuses {s.Nation(Nation).Name}'s terms ({MilitaryActions.Describe(sim, Terms)}).");
            MilitaryModel.Touch(s);
        }
    }
}

/// <summary>Answers an AI's peace offer.</summary>
[CommandType("military.answer_peace")]
public sealed class AnswerPeaceCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Offer { get; set; }
    public bool Accept { get; set; }

    public string? Validate(Simulation sim)
    {
        var o = sim.State.Military.Offers.FirstOrDefault(x => x.Id == Offer);
        if (o is null) return "No such offer.";
        return o.To == Nation ? null : "Not our offer.";
    }

    public void Apply(Simulation sim)
    {
        var s = sim.State;
        var o = s.Military.Offers.First(x => x.Id == Offer);
        s.Military.Offers.Remove(o);
        var w = MilitaryModel.War(s, o.War);
        if (w is null) return;
        if (Accept && MilitaryModel.TermsProblem(sim, w, o.From, o.Terms) is null) MilitaryActions.MakePeace(sim, w, o.From, o.Terms);
        else if (!Accept) MilitaryActions.Log(sim, "refused", Nation, o.From, $"{s.Nation(Nation).Name} refuses {s.Nation(o.From).Name}'s terms.");
    }
}

/// <summary>Leaves a war we joined (not as a leader) with a white peace.</summary>
[CommandType("military.leave_war")]
public sealed class LeaveWarCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int War { get; set; }

    public string? Validate(Simulation sim)
    {
        if (PoliticsCommands.Nation(sim, Nation) is { } e) return e;
        var w = MilitaryModel.War(sim.State, War);
        if (w is null || !w.Involves(Nation)) return "We are not in that war.";
        return Nation == w.AttackerLeader || Nation == w.DefenderLeader ? "War leaders must make peace for their side." : null;
    }

    public void Apply(Simulation sim) => MilitaryActions.SeparatePeace(sim, MilitaryModel.War(sim.State, War)!, Nation);
}

/// <summary>Starts an undeclared border conflict with a neighbour.</summary>
[CommandType("military.start_conflict")]
public sealed class StartConflictCommand : ICommand
{
    public int Nation { get; set; }
    public int Target { get; set; }

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? Conflicts.StartProblem(sim, Nation, Target);

    public void Apply(Simulation sim) => Conflicts.Start(sim, Nation, Target);
}

/// <summary>Escalates one of our conflicts into a formal war, with our most justified casus belli.</summary>
[CommandType("military.escalate_conflict")]
public sealed class EscalateConflictCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Conflict { get; set; }

    public string? Validate(Simulation sim)
    {
        var c = sim.State.Military.Conflicts.FirstOrDefault(x => x.Id == Conflict);
        return PoliticsCommands.Nation(sim, Nation) ?? (c is null ? "No such conflict." : Conflicts.EscalateProblem(sim, Nation, c));
    }

    public void Apply(Simulation sim) => Conflicts.Escalate(sim, sim.State.Military.Conflicts.First(x => x.Id == Conflict), Nation);
}

/// <summary>Offers a ceasefire in one of our conflicts; an AI answers at once.</summary>
[CommandType("military.offer_ceasefire")]
public sealed class OfferCeasefireCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Conflict { get; set; }

    public string? Validate(Simulation sim)
    {
        var c = sim.State.Military.Conflicts.FirstOrDefault(x => x.Id == Conflict);
        return PoliticsCommands.Nation(sim, Nation) ?? (c is null ? "No such conflict." : !c.Involves(Nation) ? "Not our conflict." : null);
    }

    public void Apply(Simulation sim)
    {
        var s = sim.State;
        var c = s.Military.Conflicts.First(x => x.Id == Conflict);
        int other = c.A == Nation ? c.B : c.A;
        if (Conflicts.CeasefireAccepted(sim, c, other)) Conflicts.Ceasefire(sim, c);
        else MilitaryActions.Log(sim, "ceasefire_refused", other, Nation, $"{s.Nation(other).Name} refuses a ceasefire in the {c.Name}.");
    }
}

/// <summary>Imposes a sanction on another nation: embargo, freeze (asset freeze) or banking (banking cutoff).</summary>
[CommandType("military.impose_sanction")]
public sealed class ImposeSanctionCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }
    public string Kind { get; set; } = "embargo";

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? Brakes.ImposeProblem(sim, Nation, Target, Kind);

    public void Apply(Simulation sim) => Brakes.Impose(sim, Nation, Target, Kind);
}

/// <summary>Lifts one of our sanctions.</summary>
[CommandType("military.lift_sanction")]
public sealed class LiftSanctionCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }
    public string Kind { get; set; } = "embargo";

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? (Brakes.Has(sim.State, Nation, Target, Kind) ? null : "No such sanction.");

    public void Apply(Simulation sim) => Brakes.Lift(sim, Nation, Target, Kind);
}

/// <summary>Joins a coalition against an aggressor: we will join any war it starts.</summary>
[CommandType("military.join_coalition")]
public sealed class JoinCoalitionCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Coalition { get; set; }

    public string? Validate(Simulation sim)
    {
        var c = sim.State.Military.Coalitions.FirstOrDefault(x => x.Id == Coalition);
        return PoliticsCommands.Nation(sim, Nation) ?? (c is null ? "No such coalition." : Brakes.JoinProblem(sim, Nation, c));
    }

    public void Apply(Simulation sim) => Brakes.Join(sim, Nation, sim.State.Military.Coalitions.First(x => x.Id == Coalition));
}

/// <summary>Leaves a coalition.</summary>
[CommandType("military.leave_coalition")]
public sealed class LeaveCoalitionCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Coalition { get; set; }

    public string? Validate(Simulation sim)
    {
        var c = sim.State.Military.Coalitions.FirstOrDefault(x => x.Id == Coalition);
        return PoliticsCommands.Nation(sim, Nation) ?? (c is null ? "No such coalition." : !c.Members.Contains(Nation) ? "Not a member." : null);
    }

    public void Apply(Simulation sim) => Brakes.Leave(sim, Nation, sim.State.Military.Coalitions.First(x => x.Id == Coalition));
}

/// <summary>Pays (or stops paying) to rebuild war-damaged provinces faster.</summary>
[CommandType("military.reconstruction")]
public sealed class ReconstructionCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public bool On { get; set; }

    public string? Validate(Simulation sim) => Politics.PoliticsCommands.Nation(sim, Nation);

    public void Apply(Simulation sim)
    {
        sim.State.Nation(Nation).Military.Reconstruction = On;
        MilitaryModel.Touch(sim.State);
    }
}
