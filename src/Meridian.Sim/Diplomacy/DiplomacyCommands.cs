using Meridian.Sim.Commands;
using Meridian.Sim.Politics;

namespace Meridian.Sim.Diplomacy;

/// <summary>Offers a treaty (alliance, guarantee, access, non_aggression, research). The other side decides at once (see the acceptance breakdown).</summary>
[CommandType("diplomacy.offer_treaty")]
public sealed class OfferTreatyCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }
    public string Kind { get; set; } = "";

    public string? Validate(Simulation sim)
        => PoliticsCommands.Nation(sim, Nation) ?? PoliticsCommands.Nation(sim, Target) ?? DiplomacyActions.TreatyProblem(sim, Kind, Nation, Target);

    public void Apply(Simulation sim)
    {
        var r = DiplomacyActions.Offer(sim, Kind, Nation, Target);
        if (r == "Declined.")
            DiplomacyActions.Log(sim, "declined", Target, Nation, $"{sim.State.Nation(Target).Name} declines {sim.State.Nation(Nation).Name}'s {DiplomacyActions.Label(Kind)}.");
    }
}

/// <summary>Ends a treaty early (the other side resents it).</summary>
[CommandType("diplomacy.cancel_treaty")]
public sealed class CancelTreatyCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }
    public string Kind { get; set; } = "";

    public string? Validate(Simulation sim)
        => PoliticsCommands.Nation(sim, Nation) ?? (DiplomacyModel.TreatiesBetween(sim.State, Nation, Target).Any(t => t.Kind == Kind) ? null : "No such treaty.");

    public void Apply(Simulation sim) => DiplomacyActions.Cancel(sim, Kind, Nation, Target);
}

/// <summary>Sends (Start = true) or recalls an envoy improving relations with the target.</summary>
[CommandType("diplomacy.envoy")]
public sealed class EnvoyCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }
    public bool Start { get; set; } = true;

    public string? Validate(Simulation sim)
        => PoliticsCommands.Nation(sim, Nation) ?? (Start ? DiplomacyActions.EnvoyProblem(sim, Nation, Target)
            : sim.State.Diplomacy.Envoys.Any(e => e.From == Nation && e.To == Target) ? null : "No envoy there.");

    public void Apply(Simulation sim)
    {
        if (Start) DiplomacyActions.StartEnvoy(sim.State, Nation, Target);
        else DiplomacyActions.StopEnvoy(sim.State, Nation, Target);
    }
}

[CommandType("diplomacy.insult")]
public sealed class InsultCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? DiplomacyActions.InsultProblem(sim, Nation, Target);
    public void Apply(Simulation sim) => DiplomacyActions.Insult(sim, Nation, Target);
}

/// <summary>Names our rival of a kind (military, economic, technology), replacing the current one; Target 0 with Replace drops a rival.</summary>
[CommandType("diplomacy.set_rival")]
public sealed class SetRivalCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }
    public string Kind { get; set; } = "military";
    public int Replace { get; set; }

    public string? Validate(Simulation sim)
    {
        if (PoliticsCommands.Nation(sim, Nation) is { } e) return e;
        if (Target == 0) return sim.State.Nation(Nation).Rivals.Contains(Replace) ? null : "Not a rival.";
        return PoliticsCommands.Nation(sim, Target) ?? DiplomacyActions.RivalProblem(sim, Nation, Target, Kind);
    }

    public void Apply(Simulation sim)
    {
        if (Target == 0) DiplomacyActions.DropRival(sim, Nation, Replace);
        else DiplomacyActions.SetRival(sim, Nation, Target, Kind);
    }
}

/// <summary>Applies to join a bloc: the members vote at once.</summary>
[CommandType("diplomacy.join_bloc")]
public sealed class JoinBlocCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Bloc { get; set; }

    public string? Validate(Simulation sim)
    {
        var b = DiplomacyActions.Bloc(sim.State, Bloc);
        return PoliticsCommands.Nation(sim, Nation) ?? (b is null ? "No such bloc." : DiplomacyActions.JoinProblem(sim, b, Nation));
    }

    public void Apply(Simulation sim) => DiplomacyActions.Apply(sim, DiplomacyActions.Bloc(sim.State, Bloc)!, Nation);
}

[CommandType("diplomacy.leave_bloc")]
public sealed class LeaveBlocCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Bloc { get; set; }

    public string? Validate(Simulation sim)
    {
        var b = DiplomacyActions.Bloc(sim.State, Bloc);
        return PoliticsCommands.Nation(sim, Nation) ?? (b is null || !b.Members.Contains(Nation) ? "Not a member." : null);
    }

    public void Apply(Simulation sim) => DiplomacyActions.Leave(sim, DiplomacyActions.Bloc(sim.State, Bloc)!, Nation);
}

/// <summary>Asks the other members to expel a member: they vote by opinion.</summary>
[CommandType("diplomacy.expel")]
public sealed class ExpelCommand : ICommand
{
    public int Nation { get; set; }
    public int Bloc { get; set; }
    public int Target { get; set; }

    public string? Validate(Simulation sim)
    {
        var b = DiplomacyActions.Bloc(sim.State, Bloc);
        var p = DiplomacyParams.For(sim.Content);
        if (PoliticsCommands.Nation(sim, Nation) is { } e) return e;
        if (b is null || !b.Members.Contains(Nation)) return "Not a member.";
        if (!b.Members.Contains(Target) || Target == Nation) return "Not another member.";
        return sim.State.Nation(Nation).Diplomacy.Influence < p.CostJoinBloc ? $"Needs {p.CostJoinBloc:0} influence." : null;
    }

    public void Apply(Simulation sim)
    {
        var s = sim.State;
        var b = DiplomacyActions.Bloc(s, Bloc)!;
        s.Nation(Nation).Diplomacy.Influence -= DiplomacyParams.For(sim.Content).CostJoinBloc;
        if (DiplomacyActions.ExpelVote(sim, b, Target, Nation)) DiplomacyActions.Leave(sim, b, Target, expelled: true);
        else DiplomacyActions.Log(sim, "expel_failed", Nation, Target, $"The {b.Name} refuses to expel {s.Nation(Target).Name}.");
    }
}

/// <summary>Founds a bloc (alliance, economic or regional) with a partner, who must agree.</summary>
[CommandType("diplomacy.found_bloc")]
public sealed class FoundBlocCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Partner { get; set; }
    public string Kind { get; set; } = "";

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? (sim.State.HumanNations.Contains(Partner) ? "Human partner approval required." : DiplomacyActions.FoundProblem(sim, Nation, Partner, Kind));

    public void Apply(Simulation sim)
    {
        if (Partner == sim.State.PlayerNation || DiplomacyActions.AcceptsFounding(sim, Nation, Partner, Kind)) DiplomacyActions.Found(sim, Nation, Partner, Kind);
        else DiplomacyActions.Log(sim, "declined", Partner, Nation, $"{sim.State.Nation(Partner).Name} declines to found a bloc with {sim.State.Nation(Nation).Name}.");
    }
}

/// <summary>Tables a Council resolution (condemn, sanction, lift_sanctions, recognize, add_seat), decided at the next session.</summary>
[CommandType("diplomacy.propose")]
public sealed class ProposeResolutionCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Kind { get; set; } = "";
    public int Target { get; set; }

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? Council.ProposeProblem(sim, Nation, Kind, Target);
    public void Apply(Simulation sim) => Council.Propose(sim, Nation, Kind, Target);
}

/// <summary>Sets the player's vote on a pending resolution: 1 yes, -1 no, 0 abstain.</summary>
[CommandType("diplomacy.vote")]
public sealed class VoteCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Resolution { get; set; }
    public int Vote { get; set; }

    public string? Validate(Simulation sim)
    {
        if (PoliticsCommands.Nation(sim, Nation) is { } e) return e;
        if (Vote is < -1 or > 1) return "Vote 1, 0 or -1.";
        return sim.State.Diplomacy.Council.Pending.Any(r => r.Id == Resolution) ? null : "No such pending resolution.";
    }

    public void Apply(Simulation sim)
    {
        var votes = sim.State.Nation(Nation).Diplomacy.Votes;
        if (Vote == 0) votes.Remove(Resolution);
        else votes[Resolution] = Vote;
        DiplomacyModel.Touch(sim.State);
    }
}

[CommandType("diplomacy.recognize")]
public sealed class RecognizeCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }

    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? DiplomacyActions.RecognizeProblem(sim.State, Nation, Target);
    public void Apply(Simulation sim) => DiplomacyActions.Recognize(sim, Nation, Target);
}

/// <summary>Accepts or declines an offer made to the player.</summary>
[CommandType("diplomacy.answer_offer")]
public sealed class AnswerOfferCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Offer { get; set; }
    public bool Accept { get; set; }

    public string? Validate(Simulation sim)
        => sim.State.Diplomacy.Offers.Any(o => o.Id == Offer && o.To == Nation) ? null : "No such offer.";

    public void Apply(Simulation sim) => DiplomacyActions.Answer(sim, sim.State.Diplomacy.Offers.First(o => o.Id == Offer), Accept);
}
