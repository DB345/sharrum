using Meridian.Sim.Military;
using Meridian.Sim.Politics;
using Meridian.Sim.Technology;
using Meridian.Sim.World;

namespace Meridian.Sim.Intelligence;

/// <summary>Shared rules for the diplomacy panel, commands and AI.</summary>
public sealed class Desk(Simulation sim, int nation, int target)
{
    private readonly GameState s = sim.State;
    private readonly NationState home = sim.State.Nation(nation), foreign = sim.State.Nation(target);
    private Agency Agency => home.Agency;
    private readonly IntelligenceParams rules = IntelligenceParams.For(sim.Content);
    public int Months => Agency.Networks.GetValueOrDefault(target);
    public int Required => rules.NetworkMonths;
    public double Cost(Mission m) => home.Economy.Gdp * (m switch
    {
        Mission.Network => rules.AgencyShare,
        Mission.Counterintelligence => Agency.Defense ? 0 : rules.DefenseShare,
        Mission.StandDown => 0,
        _ => rules.ActionShare
    });
    private double Defense => foreign.Agency.Defense ? rules.Defense : 0;
    public double Success => Math.Clamp(rules.Success - Defense, 0, 1);
    public double Detection(Mission m) => Math.Clamp(rules.Detection + Defense +
        (m is Mission.Assassinate or Mission.Discredit ? rules.LeaderRisk : 0), 0, 1);

    private TechDef? TechnologyTarget() => TechCatalog.For(sim.Content).Techs.FirstOrDefault(t =>
        foreign.Tech.Known[t.Index] && TechModel.Available(t, home.Tech));
    private Corporations.CorporationState? Company() => s.Corporations.Corporations
        .Where(c => c.Home == target && c.Wealth > 0).MaxBy(c => c.Wealth);
    private UnitState? DamagedUnit() => s.Military.Armies.Where(a => a.Owner == target)
        .SelectMany(a => a.Units).Where(u => u.Strength < 1).MinBy(u => u.Strength);
    private FactionState? Opposition() => foreign.Politics.Factions
        .Where(f => f.Faction != foreign.Politics.Leader.Faction).MaxBy(f => f.Influence);

    public string? Problem(Mission m)
    {
        if (Cost(m) > 0 && home.Economy.Treasury < Cost(m)) return "Insufficient treasury.";
        if (m >= Mission.StealTech && Months < Required) return "Build a network first.";
        if ((m is Mission.Fund or Mission.Arms or Mission.Volunteers) &&
            !s.Military.Wars.Any(w => w.Involves(target) && !w.Involves(nation)))
            return "Requires a foreign war in which we are neutral.";
        return m switch
        {
            Mission.Network when Agency.Focus == target => "Already building here.",
            Mission.StandDown when Agency.Focus == 0 => "No active network.",
            Mission.Fight or Mission.Negotiate or Mission.HirePmc when Agency.Group == null => "No domestic movement.",
            Mission.Fight when MilitaryModel.UnitsOf(s, nation, Agency.Group!.Province) == 0 => "Station troops in the province.",
            Mission.Arms when DamagedUnit() == null => "No depleted army.",
            Mission.Volunteers when home.Military.Manpower < rules.Volunteers ||
                foreign.Military.ManpowerMax - foreign.Military.Manpower < rules.Volunteers => "Requires available volunteers and space in their reserves.",
            Mission.StealTech when TechnologyTarget() == null => "No accessible technology.",
            Mission.CorporateSecrets when Company() == null => "No local headquarters.",
            Mission.Election when foreign.Politics.NextElectionDay <= 0 || Opposition() == null => "No contested election.",
            Mission.DelayProgram when foreign.Strategic.Project != Deterrence.Project.Acquisition || foreign.Strategic.Months == 0 => "No program progress to disrupt.",
            Mission.NuclearCommand when foreign.Strategic.Tier == Deterrence.Tier.None => "No strategic status.",
            Mission.NuclearCommand when foreign.Agency.GapUntil > s.Clock.Date.DayNumber => "Command already disrupted.",
            _ => null
        };
    }

    public void Execute(Mission m)
    {
        s.Diplomacy.Revision++;
        if (m == Mission.Network) { Agency.Focus = target; return; }
        if (m == Mission.StandDown) { Agency.Focus = 0; return; }
        if (m == Mission.Counterintelligence) { Agency.Defense = !Agency.Defense; return; }
        double cost = Cost(m);
        Meridian.Sim.Finance.Ledger.Post(home.Economy, "Intelligence operations", -(cost));
        s.EconomyRevision++;
        if (m <= Mission.HirePmc)
        {
            var g = Agency.Group!;
            if (m == Mission.Negotiate)
            {
                var province = s.Province(g.Province);
                province.Separatism = Math.Max(0, province.Separatism - rules.Settlement);
                Agency.Group = null;
            }
            else if ((g.Units -= m == Mission.HirePmc ? rules.Units : 1) <= 0) Agency.Group = null;
            return;
        }
        if (m <= Mission.Volunteers)
        {
            Agency.AidPackages++;
            if (m == Mission.Fund) Meridian.Sim.Finance.Ledger.Post(foreign.Economy, "Covert funding received", (cost));
            else if (m == Mission.Arms)
            {
                var u = DamagedUnit()!;
                u.Strength = Math.Min(1, u.Strength + rules.Arms);
            }
            else
            {
                home.Military.Manpower -= rules.Volunteers;
                foreign.Military.Manpower += rules.Volunteers;
            }
            return;
        }

        Agency.Networks.Remove(target);
        Agency.Operations++;
        Agency.LastTarget = target;
        bool success = s.Rng.Chance(Success), caught = s.Rng.Chance(Detection(m));
        if (success) Effect(m);
        Agency.Report = $"{m} in {foreign.Name} {(success ? "succeeded" : "failed")}, {(caught ? "exposed" : "undetected")}.";
        if (!caught) return;

        Agency.Incidents++;
        foreign.Agency.Claims[nation] = s.Clock.Date.DayNumber + rules.ClaimDays;
        double severity = m == Mission.NuclearCommand ? sim.Content.Defines.GetDouble("deterrence.incident_factor") : 1;
        MilitaryActions.AddOrMerge(s, target, nation, "espionage", rules.Opinion * severity, rules.Decay);
        MilitaryActions.Log(sim, "espionage", nation, target, $"{foreign.Name} exposed a {home.Adjective} operation ({m}).");
        if (!s.IsHuman(target) && s.Rng.Chance(rules.Sanction) && Brakes.ImposeProblem(sim, target, nation, "embargo") == null)
            Brakes.Impose(sim, target, nation, "embargo");
    }

    private void Effect(Mission m)
    {
        var p = foreign.Politics;
        var capital = s.Province(foreign.Capital);
        switch (m)
        {
            case Mission.StealTech:
                TechModel.Learn(sim, nation, TechnologyTarget()!.Index, TechSource.Espionage, target);
                break;
            case Mission.Industry:
                capital.BombDamage = Math.Min(MilitaryParams.For(sim.Content).AirBombMax, capital.BombDamage + rules.Damage);
                break;
            case Mission.DelayProgram:
                foreign.Strategic.Months = Math.Max(0, foreign.Strategic.Months - sim.Content.Defines.GetInt("deterrence.delay_months"));
                break;
            case Mission.NuclearCommand:
                foreign.Agency.GapUntil = s.Clock.Date.DayNumber + rules.GapDays;
                break;
            case Mission.Election: Opposition()!.Funding += rules.Campaign; break;
            case Mission.Separatists:
            case Mission.Insurgents:
                var province = s.Provinces.Where(x => x.Owner == target).MaxBy(x => x.Separatism)!;
                if (m == Mission.Separatists) province.Separatism = Math.Min(100, province.Separatism + rules.Shock);
                var g = foreign.Agency.Group ??= new Movement { Province = province.Id, Kind = m.ToString() };
                g.Funding += rules.Funding;
                g.Units = Math.Min(rules.MaxUnits, g.Units + rules.Units);
                break;
            case Mission.Claim: Agency.Claims[target] = s.Clock.Date.DayNumber + rules.ClaimDays; break;
            case Mission.Assassinate: PoliticsActions.NewLeader(sim, foreign, p.Leader.Faction, s.Rng); break;
            case Mission.Discredit: p.Legitimacy = Math.Max(0, p.Legitimacy - rules.Shock); break;
            case Mission.CorporateSecrets:
                var company = Company()!;
                double value = company.Wealth * rules.Secrets;
                company.Wealth -= value;
                Meridian.Sim.Finance.Ledger.Post(home.Economy, "Intelligence operations", (value));
                s.Corporations.Revision++;
                break;
            case Mission.Propaganda: p.Approval = Math.Max(0, p.Approval - rules.Shock); break;
            case Mission.Coup:
                p.Legitimacy = Math.Max(0, p.Legitimacy - rules.Shock);
                foreign.Economy.Stability = Math.Max(-3, foreign.Economy.Stability - rules.Pressure);
                break;
        }
    }
}
