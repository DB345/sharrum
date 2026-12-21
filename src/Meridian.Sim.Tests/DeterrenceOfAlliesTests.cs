using Meridian.Sim.Deterrence;
using Meridian.Sim.Military;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

/// <summary>
/// Alpha 6.8 (Claude): an attacker weighs the whole coalition behind its target: navies and air forces, the protectors'
/// own allies, and the nuclear umbrella of an ally or guarantor.
/// </summary>
public class DeterrenceOfAlliesTests
{
    private static Simulation NewSim() => Simulation.NewGame(TestContent.Load(), 1);
    private static NationState Named(Simulation sim, string name) => sim.State.Nations.First(n => n.Name == name);

    [Fact]
    public void NaviesAndAirForcesCountAndTheNavyCountsMostAcrossTheSea()
    {
        var sim = NewSim();
        var p = MilitaryParams.For(sim.Content);
        var f = MilitaryAiSystem.Forces.Of(sim);
        int usa = Named(sim, "United States").Id;
        Assert.True(f.Naval[usa] > 0 && f.Air[usa] > 0);
        double border = f.Strength(p, usa, false), overseas = f.Strength(p, usa, true);
        Assert.Equal(f.Land[usa] + p.AiWarNavalWeight * f.Naval[usa] + p.AiWarAirWeight * f.Air[usa], border, 1e-9);
        Assert.True(overseas > border);
    }

    [Fact]
    public void AProtectorBringsItsOwnAllies()
    {
        var sim = NewSim();
        var p = MilitaryParams.For(sim.Content);
        var f = MilitaryAiSystem.Forces.Of(sim);
        int chn = Named(sim, "China").Id, twn = Named(sim, "Taiwan").Id, usa = Named(sim, "United States").Id, jpn = Named(sim, "Japan").Id;
        double taiwan = MilitaryAiSystem.SideStrength(sim, f, twn, false, chn, true);
        double alone = f.Strength(p, twn, true) + p.AiWarAllyWeight * f.Strength(p, usa, true);
        // The US guarantee, plus the US's allies (Japan among them) at the second-degree weight.
        Assert.True(taiwan >= alone + p.AiWarAllyWeight * p.AiWarSecondAllyWeight * f.Strength(p, jpn, true) - 1e-9);
        // An attacker's own allies only count when willing, and never their allies.
        double china = MilitaryAiSystem.SideStrength(sim, f, chn, true, twn, true);
        Assert.True(china <= f.Strength(p, chn, true) + p.AiWarAllyWeight * f.Strength(p, Named(sim, "North Korea").Id, true) + 1e-9);
    }

    [Fact]
    public void AnAlliesArsenalShieldsItsPartners()
    {
        var sim = NewSim();
        var s = sim.State;
        int chn = Named(sim, "China").Id, twn = Named(sim, "Taiwan").Id, jpn = Named(sim, "Japan").Id, usa = Named(sim, "United States").Id;
        Assert.True(Strategy.Umbrella(s, twn, chn)); // US guarantee
        Assert.True(Strategy.Umbrella(s, jpn, chn)); // US alliance
        Assert.False(Strategy.Umbrella(s, twn, usa)); // the protector itself is not deterred by its own arsenal
        // A nation with no nuclear-armed ally or guarantor has no umbrella.
        var bare = s.Nations.First(n => n.Exists && !Diplomacy.DiplomacyModel.Allies(s, n.Id).Any() && !s.Diplomacy.Treaties.Any(t => t.Kind == "guarantee" && t.B == n.Id));
        Assert.False(Strategy.Umbrella(s, bare.Id, chn));
    }
}
