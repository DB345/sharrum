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
public sealed class RecruitCommand : ICommand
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
public sealed class MoveArmyCommand : ICommand
{
    public int Nation { get; set; }
    public int Army { get; set; }
    public int Province { get; set; }

    public string? Validate(Simulation sim) => MilChecks.OwnArmy(sim, Nation, Army, out var a) ?? MilitaryActions.MoveProblem(sim, a!, Province);

    public void Apply(Simulation sim)
    {
        var a = MilitaryModel.Army(sim.State, Army)!;
        MilitaryActions.Move(sim, a, Province);
        a.Objective = 0;
    }
}

/// <summary>Splits an army in two (every other unit leaves).</summary>
[CommandType("military.split")]
public sealed class SplitArmyCommand : ICommand
{
    public int Nation { get; set; }
    public int Army { get; set; }

    public string? Validate(Simulation sim)
    {
        if (MilChecks.OwnArmy(sim, Nation, Army, out var a) is { } e) return e;
        if (a!.Units.Count < 2) return "Too few units to split.";
        return MilitaryActions.InBattle(sim.State, Army) ? "The army is in battle." : null;
    }

    public void Apply(Simulation sim) => MilitaryActions.Split(sim, MilitaryModel.Army(sim.State, Army)!);
}

/// <summary>Merges another army standing in the same province into this one.</summary>
[CommandType("military.merge")]
public sealed class MergeArmiesCommand : ICommand
{
    public int Nation { get; set; }
    public int Army { get; set; }
    public int Other { get; set; }

    public string? Validate(Simulation sim)
    {
        if (MilChecks.OwnArmy(sim, Nation, Army, out var a) is { } e) return e;
        if (MilChecks.OwnArmy(sim, Nation, Other, out var b) is { } e2) return e2;
        if (Army == Other) return "Same army.";
        if (a!.Location != b!.Location) return "The armies are not in the same province.";
        return MilitaryActions.InBattle(sim.State, Army) || MilitaryActions.InBattle(sim.State, Other) ? "An army is in battle." : null;
    }

    public void Apply(Simulation sim) => MilitaryActions.Merge(sim, MilitaryModel.Army(sim.State, Army)!, MilitaryModel.Army(sim.State, Other)!);
}

/// <summary>Disbands an army; its men return to the manpower pool.</summary>
[CommandType("military.disband")]
public sealed class DisbandArmyCommand : ICommand
{
    public int Nation { get; set; }
    public int Army { get; set; }

    public string? Validate(Simulation sim) => MilChecks.OwnArmy(sim, Nation, Army, out _)
        ?? (MilitaryActions.InBattle(sim.State, Army) ? "The army is in battle." : null);

    public void Apply(Simulation sim) => MilitaryActions.DisbandArmy(sim, MilitaryModel.Army(sim.State, Army)!);
}

/// <summary>Hires a general (General 0) or puts one in command of an army.</summary>
[CommandType("military.general")]
public sealed class GeneralCommand : ICommand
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
public sealed class DeclareWarCommand : ICommand
{
    public int Nation { get; set; }
    public int Target { get; set; }
    public string Cb { get; set; } = "none";

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? MilitaryModel.WarProblem(sim, Nation, Target, Cb);

    public void Apply(Simulation sim) => MilitaryActions.DeclareWar(sim, Nation, Target, Cb);
}

/// <summary>Offers peace terms to the other war leader; an AI answers at once.</summary>
[CommandType("military.offer_peace")]
public sealed class OfferPeaceCommand : ICommand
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
        else MilitaryActions.Log(sim, "refused", other, Nation, $"{s.Nation(other).Name} refuses {s.Nation(Nation).Name}'s terms ({MilitaryActions.Describe(sim, Terms)}).");
    }
}

/// <summary>Answers an AI's peace offer.</summary>
[CommandType("military.answer_peace")]
public sealed class AnswerPeaceCommand : ICommand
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
public sealed class LeaveWarCommand : ICommand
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
