using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Ideas;
using Meridian.Sim.Military;
using Meridian.Sim.Persistence;
using Meridian.Sim.Politics;
using Meridian.Sim.World;

namespace Meridian.Sim.Tests;

public class FocusTests
{
    private static Simulation NewSim() => Simulation.NewGame(TestContent.Load(), 1);
    private static NationState Nation(Simulation sim, string code) => sim.State.Nation(sim.Map.Countries.Single(c => c.RealRef == code).Id);
    private static NationState Playing(Simulation sim, string code)
    {
        var n = Nation(sim, code);
        sim.State.PlayerNation = n.Id;
        return n;
    }

    private static void Complete(Simulation sim, NationState n, params string[] ids)
    {
        var cat = FocusCatalog.For(sim.Content);
        foreach (var id in ids) Focuses.Finish(sim, new AmbitionWorld(sim), n, cat.Get(id)!);
    }

    [Fact]
    public void AFocusTakesYearsAndItsGainsStay()
    {
        var sim = NewSim();
        var n = Playing(sim, "ITA");
        var cat = FocusCatalog.For(sim.Content);
        Assert.NotNull(new ChooseFocusCommand { Nation = n.Id, Focus = "universities" }.Validate(sim)); // schools come first
        Assert.NotNull(new ChooseFocusCommand { Nation = n.Id, Focus = "nonsense" }.Validate(sim));
        var cmd = new ChooseFocusCommand { Nation = n.Id, Focus = "schools_first" };
        Assert.Null(cmd.Validate(sim));
        cmd.Apply(sim);
        Assert.NotNull(new ChooseFocusCommand { Nation = n.Id, Focus = "rearm" }.Validate(sim)); // one at a time
        double research = n.Tech.Effects.Research;
        for (int i = 0; i < 12 * cat.Get("schools_first")!.Years; i++) { Assert.DoesNotContain("schools_first", n.Focus.Done); Focuses.Monthly(sim); }
        Assert.Contains("schools_first", n.Focus.Done);
        Assert.Equal("", n.Focus.Current); // the player chooses the next one
        Assert.Equal(research + 0.01, n.Tech.Effects.Research, 6);
        Assert.Null(new ChooseFocusCommand { Nation = n.Id, Focus = "universities" }.Validate(sim));
    }

    [Fact]
    public void SomeFocusesCloseOthersAndSomeRepeat()
    {
        var sim = NewSim();
        var n = Playing(sim, "ITA");
        var cat = FocusCatalog.For(sim.Content);
        Complete(sim, n, "schools_first", "social_contract", "clinics", "silver_years", "civic_pride");
        Assert.Contains("Closed", Focuses.Problem(cat, n, cat.Get("national_unity")!));
        Assert.Null(Focuses.Problem(cat, n, cat.Get("civic_pride")!));
        Assert.Equal("Completed.", Focuses.Problem(cat, n, cat.Get("clinics")!));
    }

    [Fact]
    public void ConquestFocusesGiveClaimsWithLandToWin()
    {
        var sim = NewSim();
        var s = sim.State;
        var n = Playing(sim, "BRA");
        Complete(sim, n, "rearm", "rightful_borders");
        Assert.InRange(n.Focus.Claims.Count, 1, 3);
        int target = s.Province(n.Focus.Claims[0].Province).Owner;
        Assert.DoesNotContain(n.Focus.Claims, c => c.Province == s.Nation(target).Capital);
        Assert.Contains("claim", MilitaryModel.CasusBelli(sim, n.Id, target));
        Assert.Equal(n.Focus.Claims.Select(c => c.Province), WarAims.Goal(sim, n.Id, target, "claim"));
        Assert.True(DiplomacyModel.Opinion(sim, target, n.Id) < 0 || DiplomacyModel.Modifier(s, target, n.Id, "claims_our_land") is not null);
        // Land we win is no longer claimed, and other claims lapse.
        MilitaryActions.Cede(sim, target, n.Id, new[] { n.Focus.Claims[0].Province });
        int left = n.Focus.Claims.Count - 1;
        Focuses.Monthly(sim);
        Assert.Equal(left, n.Focus.Claims.Count);
        foreach (var c in n.Focus.Claims) c.UntilDay = s.Clock.Date.DayNumber;
        Focuses.Monthly(sim);
        Assert.Empty(n.Focus.Claims);
    }

    [Fact]
    public void LeadersHaveACharacterThatSteersTheNation()
    {
        var sim = NewSim();
        var c = LeaderCatalog.For(sim.Content);
        Assert.All(sim.State.Nations.Where(n => n.Exists), n => Assert.NotNull(Leaders.Temperament(c, n.Politics.Leader)));
        Assert.True(sim.State.Nations.Select(n => n.Politics.Leader.Temperament).Distinct().Count() == c.Temperaments.Count);
        var it = Nation(sim, "FRA");
        void Character(string temperament, string dream)
        {
            it.Politics.Leader.Temperament = c.Temperaments.Single(t => t.Id == temperament).Index;
            it.Politics.Leader.Dream = c.Dreams.Single(d => d.Id == dream).Index;
            it.Focus = new NationFocus();
        }
        string First()
        {
            Focuses.AiChoose(sim, new AmbitionWorld(sim), it);
            return FocusCatalog.For(sim.Content).Get(it.Focus.Current)!.Theme;
        }
        Character("ruthless", "empire");
        double fierce = Leaders.War(sim, it, Nation(sim, "BEL").Id);
        Assert.Equal("power", First());
        Assert.True(Leaders.Grasping(sim, it));
        Character("idealist", "care");
        Assert.True(Leaders.War(sim, it, Nation(sim, "BEL").Id) < fierce / 3);
        Assert.Equal("people", First());
        // Doing what the leader dreams of pays.
        double before = it.Politics.Legitimacy = 50;
        Leaders.Fulfil(sim, it, "economy");
        Assert.Equal(before, it.Politics.Legitimacy);
        Leaders.Fulfil(sim, it, "people");
        Assert.True(it.Politics.Legitimacy > before);
    }

    [Fact]
    public void AiNationsWorkOnFocusesAndTheyAreSaved()
    {
        var sim = NewSim();
        sim.RunUntil(new GameDate(1999, 3, 1));
        Assert.All(sim.State.Nations.Where(n => n.Exists), n => Assert.NotEqual("", n.Focus.Current));
        // Not everyone wants the same thing.
        Assert.True(sim.State.Nations.Where(n => n.Exists).Select(n => FocusCatalog.For(sim.Content).Get(n.Focus.Current)!.Theme).Distinct().Count() >= 3);
        Complete(sim, Nation(sim, "BRA"), "rearm", "rightful_borders");
        var loaded = Simulation.FromState(SaveGame.Deserialize(SaveGame.Serialize(sim.State, sim.Content.ContentHash)).State, sim.Content);
        Assert.Equal(sim.StateHash(), loaded.StateHash());
        Assert.NotEmpty(Nation(loaded, "BRA").Focus.Claims);
        sim.RunUntil(new GameDate(1999, 5, 1));
        loaded.RunUntil(new GameDate(1999, 5, 1));
        Assert.Equal(sim.StateHash(), loaded.StateHash());
    }

    [Fact]
    public void TheTabShowsTheTreeAndTheLeader()
    {
        var sim = NewSim();
        var n = Playing(sim, "USA");
        var view = PlayerFocus.Build(sim, n.Id)!;
        Assert.Equal(4, view.Columns.Length);
        Assert.Contains(n.Politics.Leader.Name, view.Leader);
        Assert.All(view.Columns.SelectMany(c => c.Rows), r => Assert.NotEqual("", r.Gains));
        Assert.Contains(view.Columns.SelectMany(c => c.Rows), r => r.Problem is null);
        Assert.Null(PlayerFocus.Build(sim, 0));
    }
}
