using Meridian.Sim.Affairs;
using Meridian.Sim.Commands;
using Meridian.Sim.Content;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Economy;
using Meridian.Sim.Ideas;
using Meridian.Sim.Military;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim;

/// <summary>How a stand-in player's campaign ended. Shares are of the world; Middle is the GDP share halfway.
/// Income is GDP per head in dollars, Approval 0 to 100, Standing the average opinion of us weighted by GDP (0 hated, 1 loved).</summary>
public sealed record StandInResult(string Nation, string Strategy, ulong Seed, int Years, double Power, double Income, double Approval, double Standing,
    double GdpShareStart, double GdpShareMiddle, double GdpShareEnd, int ProvincesStart, int ProvincesEnd, int Wars, int WarMonths, int Defaults, bool Alive)
{
    /// <summary>Set by <see cref="StandIns.Judge"/>: the average of power, income per head and approval, each against the best of the four players.
    /// Standing is reported only: friends already pay through trade, income and safety, so scoring them too would count them twice.</summary>
    public double Outcome { get; init; }
}

public sealed record StandInCheck(string Name, bool Pass, string Detail);

/// <summary>
/// Scripted players for release tests (docs/STAND_INS.md). They give only orders a real player can give, once a week or month, and never touch the
/// state themselves. They are not part of a normal campaign.
/// </summary>
public sealed class StandIns
{
    public static readonly string[] Strategies = ["passive", "builder", "conqueror", "trader"];
    public static readonly string[] Starts = ["USA", "IRN", "ETH"];

    private readonly Simulation _sim;
    private readonly GameState _s;
    private readonly NationState _n;
    private readonly string _strategy;
    private readonly double _military, _development, _research;
    private int _wars, _warMonths, _defaults;

    private StandIns(Simulation sim, NationState n, string strategy)
    {
        (_sim, _s, _n, _strategy) = (sim, sim.State, n, strategy);
        (_military, _development, _research) = (n.Economy.Military, n.Economy.Development, n.Economy.Research);
    }

    public static StandInResult Play(ContentDatabase content, string nation, string strategy, ulong seed, int years)
    {
        if (!Strategies.Contains(strategy)) throw new ArgumentException($"Unknown strategy '{strategy}'.");
        var sim = Simulation.NewGame(content, seed);
        var n = sim.State.Nation(sim.Map.Countries.Single(c => c.RealRef == nation).Id);
        sim.State.PlayerNation = n.Id;
        var me = new StandIns(sim, n, strategy);
        double Share() => n.Exists ? n.Economy.Gdp / Math.Max(1e-9, sim.State.Nations.Where(x => x.Exists).Sum(x => x.Economy.Gdp)) : 0;
        int Provinces() => sim.State.Provinces.Count(p => p.Owner == n.Id);
        int start = sim.State.Clock.Date.Year, month = 0, provinces = Provinces();
        double first = Share(), middle = first;
        bool defaulted = false;
        if (strategy != "passive") me.Begin();
        while (n.Exists && sim.State.Clock.Date.Year < start + years)
        {
            sim.Step();
            var d = sim.State.Clock.Date;
            if (!n.Exists) break;
            if (strategy == "conqueror" && d.DayNumber % 7 == 0) me.March();
            if (d.Month == month) continue;
            month = d.Month;
            if (d.Year == start + years / 2 && d.Month == 1) middle = Share();
            if (MilitaryModel.AtWar(sim.State, n.Id)) me._warMonths++;
            if (n.Economy.DefaultMonthsLeft > 0 && !defaulted) me._defaults++;
            defaulted = n.Economy.DefaultMonthsLeft > 0;
            if (strategy != "passive") me.Month(d);
        }
        // Unspent influence is left out of power: it would punish the players who use it.
        var rank = PowerRanking.Calculate(sim, "influence").FirstOrDefault(x => x.Nation == n.Id);
        double weight = 0, liked = 0;
        foreach (var o in sim.State.Nations)
            if (o.Exists && o.Id != n.Id) { weight += o.Economy.Gdp; liked += o.Economy.Gdp * (Math.Clamp(DiplomacyModel.Opinion(sim, o.Id, n.Id), -100, 100) + 100) / 200; }
        return new StandInResult(nation, strategy, seed, years, rank?.Score ?? 0, n.Exists ? n.Economy.Gdp * 1e9 / Math.Max(1, n.Economy.Population) : 0,
            n.Exists ? n.Politics.Approval : 0, n.Exists ? liked / Math.Max(1e-9, weight) : 0, first, middle, Share(), provinces, Provinces(), me._wars, me._warMonths, me._defaults, n.Exists);
    }

    private bool Try(ICommand c)
    {
        if (c.Validate(_sim) is not null) return false;
        c.Apply(_sim);
        return true;
    }


    private void Begin()
    {
        void Minister(string department, string order) => Try(new SetDepartmentCommand { Nation = _n.Id, Department = department, Order = order });
        switch (_strategy)
        {
            case "builder": Minister(Departments.Energy, "balanced"); Minister(Departments.Industry, "balanced"); break;
            case "conqueror": Minister(Departments.Industry, "war"); Minister(Departments.Navy, "war"); break;
            case "trader": Minister(Departments.Trade, "balanced"); break;
        }
        Budget();
    }

    private void Month(GameDate d)
    {
        AnswerPeace();
        var rules = Cabinet.Rules.For(_sim);
        if (_s.Cabinet.Offices.GetValueOrDefault(_n.Id)?.Pending is { } card)
            Try(new Cabinet.Answer { Nation = _n.Id, Id = card.Id, Choice = Cabinet.CabinetSystem.Prefer(_s, _n, rules, card.Index) });
        if (d.Month is 1 or 7) Budget();
        if (_n.Ambitions.Current == "" && _n.Ambitions.Offers.Count > 0) Try(new ChooseAmbitionCommand { Nation = _n.Id, Ambition = _n.Ambitions.Offers[0] });
        if (_n.Focus.Current == "")
        {
            // Own branch first, then whatever is open.
            string theme = _strategy switch { "builder" => "economy", "conqueror" => "power", _ => "world" };
            var cat = FocusCatalog.For(_sim.Content);
            foreach (var f in cat.All.OrderBy(f => f.Theme == theme && !f.Repeat ? 0 : f.Repeat ? 2 : 1).ThenBy(f => f.Index).ToList())
                if (_n.Focus.Current == "") Try(new ChooseFocusCommand { Nation = _n.Id, Focus = f.Id });
        }
        for (int t = 0; t < _n.Ideas.Reforms.Length; t++)
            if (_n.Ideas.Reforms[t] < 0) Try(new ChooseReformCommand { Nation = _n.Id, Tier = t, Option = _strategy == "conqueror" ? 1 : 0 });
        switch (_strategy)
        {
            case "builder": Supply(); break;
            case "trader": Supply(); Befriend(d); break;
            case "conqueror": Supply(); Recruit(); Settle(); Attack(); break;
        }
    }

    /// <summary>Each strategy leans on its own spending while the treasury allows; all of them meet social needs and raise taxes when short.</summary>
    private void Budget()
    {
        var e = _n.Economy;
        var p = EconomyParams.For(_sim.Content);
        bool war = MilitaryModel.AtWar(_s, _n.Id);
        bool poor = e.Treasury < 0.03 * e.Gdp && e.Balance < 0;
        var (mil, dev, res) = _strategy switch { "builder" => (0.6, 3.0, 1.2), "conqueror" => (1.6, 0.8, 0.8), _ => (0.7, 1.1, 1.2) };
        double Set(double start, double factor) => Math.Min(p.SliderMax, start * (poor ? Math.Min(factor, 1) : factor));
        double tax = Math.Clamp(e.TaxRate + (poor ? 0.02 : e.Treasury > 0.06 * e.Gdp ? -0.01 : 0), p.TaxMin, p.TaxMax);
        Try(new SetBudgetCommand
        {
            Nation = _n.Id, TaxRate = tax, Military = Set(_military, war ? Math.Max(1, mil) : mil), Development = Set(_development, dev), Research = Set(_research, res),
            Social = Math.Min(p.SocialSliderMax, e.SocialRequired + 0.002),
        });
    }

    /// <summary>Signs with the best seller of whatever is most short.</summary>
    private void Supply()
    {
        var t = _n.Trade;
        int good = -1;
        for (int i = 0; i < t.Shortage.Length; i++) if (t.Shortage[i] > 0.02 && (good < 0 || t.Shortage[i] > t.Shortage[good])) good = i;
        if (good >= 0 && TradeAiSystem.BestSeller(_sim, _n.Id, good).Nation is > 0 and var seller) Try(new ProposeAgreementCommand { Nation = _n.Id, Target = seller });
    }

    /// <summary>Envoys and trade with the largest economies, then whatever treaties they accept.</summary>
    private void Befriend(GameDate d)
    {
        foreach (var o in _s.Nations.Where(o => o.Exists && o.Id != _n.Id).OrderByDescending(o => o.Economy.Gdp).ThenBy(o => o.Id).Take(25).ToList())
        {
            Try(new EnvoyCommand { Nation = _n.Id, Target = o.Id });
            Try(new ProposeAgreementCommand { Nation = _n.Id, Target = o.Id });
            if (d.Month != 1) continue;
            foreach (var kind in new[] { "research", "alliance", "non_aggression" })
                if (DiplomacyModel.Accepts(_sim, kind, _n.Id, o.Id)) Try(new OfferTreatyCommand { Nation = _n.Id, Target = o.Id, Kind = kind });
        }
    }

    // ---- War ----

    private void AnswerPeace()
    {
        foreach (var o in _s.Military.Offers.Where(o => o.To == _n.Id).ToList())
        {
            var w = MilitaryModel.War(_s, o.War);
            // The conqueror fights on while it is winning.
            bool accept = _strategy != "conqueror" || w is null || MilitaryModel.WarscoreFor(w, _n.Id) < 5 || _n.Military.WarExhaustion > 50;
            Try(new AnswerPeaceCommand { Nation = _n.Id, Offer = o.Id, Accept = accept });
        }
    }

    private double Fitness() => _s.Military.Armies.Where(a => a.Owner == _n.Id).SelectMany(a => a.Units).Select(u => u.Strength).DefaultIfEmpty(1).Average();

    private void Recruit()
    {
        if (Fitness() < 0.85 || _n.Economy.Treasury < 0.01 * _n.Economy.Gdp) return; // replacements first
        var p = MilitaryParams.For(_sim.Content);
        var cat = MilitaryCatalog.For(_sim.Content);
        double index = MilitaryModel.CostIndex(p, _s, _n);
        double room = MilitaryModel.LandBudget(p, _n, index) * p.AiRecruitFill - MilitaryModel.Upkeep(cat, p, _s, _n, index);
        foreach (var t in cat.Units.Where(t => t.AiWeight > 0).OrderByDescending(t => t.AiWeight))
        {
            double cost = MilitaryModel.UnitUpkeep(p, t, index);
            if (cost > room || !Try(new RecruitCommand { Nation = _n.Id, Type = t.Id, Count = 1 })) continue;
            room -= cost;
        }
    }

    /// <summary>With money saved and a rested army, attacks the land neighbour it outmatches most, with the best reason it has, or none.</summary>
    private void Attack()
    {
        if (MilitaryModel.AtWar(_s, _n.Id) || _n.Military.WarExhaustion > 10 || _n.Economy.DefaultMonthsLeft > 0 || _n.Economy.Treasury < 0.02 * _n.Economy.Gdp) return;
        if (MilitaryModel.UnitCount(_s, _n.Id) < 8 || Fitness() < 0.85) return;
        var p = MilitaryParams.For(_sim.Content);
        var forces = MilitaryAiSystem.Forces.Of(_sim);
        double best = 0;
        DeclareWarCommand? order = null;
        foreach (int o in new AmbitionWorld(_sim).LandNeighbours(_n.Id))
        {
            if (Deterrence.Strategy.Protected(_s, o, _n.Id) || Deterrence.Strategy.Umbrella(_s, o, _n.Id)) continue;
            double ratio = MilitaryAiSystem.SideStrength(_sim, forces, _n.Id, true, o, false) / Math.Max(0.01, MilitaryAiSystem.SideStrength(_sim, forces, o, false, _n.Id, false));
            if (ratio <= 1.5) continue;
            double opinion = DiplomacyModel.Opinion(_sim, _n.Id, o);
            var cause = MilitaryModel.CasusBelli(_sim, _n.Id, o).Append("none").Where(c => MilitaryModel.WarProblem(_sim, _n.Id, o, c) is null)
                .OrderByDescending(c => MilitaryModel.Justification(p, c, opinion)).FirstOrDefault();
            // Land it can claim comes first: theft costs trade and friends.
            double value = ratio + (cause == "claim" ? 100 : 0);
            if (cause is not null && value > best) (best, order) = (value, new DeclareWarCommand { Nation = _n.Id, Target = o, Cb = cause });
        }
        if (order is not null && Try(order)) _wars++;
    }

    /// <summary>
    /// Sends each free army to the nearest place it can win: an enemy army, an occupied home province or enemy land. Worn or starving armies go home
    /// to rest, and small stacks that meet are merged.
    /// </summary>
    private void March()
    {
        if (!MilitaryModel.AtWar(_s, _n.Id)) return;
        var p = MilitaryParams.For(_sim.Content);
        var enemy = new SortedDictionary<int, double>();
        foreach (var a in _s.Military.Armies)
            if (!a.AtSea && !a.Retreating && MilitaryModel.AtWar(_s, _n.Id, a.Owner)) enemy[a.Location] = enemy.GetValueOrDefault(a.Location) + MilitaryModel.ArmyPower(_sim, a);
        var goals = _s.Provinces.Where(x => MilitaryModel.HostileControl(_s, _n.Id, x.Id)).Select(x => x.Id).Union(enemy.Keys).OrderBy(x => x).ToList();
        var taken = new HashSet<int>();
        foreach (var a in _s.Military.Armies.Where(a => a.Owner == _n.Id && a.Contractor == 0 && !a.AtSea && !a.Retreating && a.Units.Count > 0 && a.Path.Count == 0
                     && !MilitaryActions.InBattle(_s, a.Id)).OrderBy(a => a.Id).ToList())
        {
            var mate = _s.Military.Armies.Where(x => x.Owner == _n.Id && x.Id < a.Id && x.Location == a.Location && x.Contractor == 0 && x.Units.Count + a.Units.Count <= p.AiStackSize)
                .OrderBy(x => x.Id).FirstOrDefault();
            if (mate is not null && Try(new MergeArmiesCommand { Nation = _n.Id, Army = mate.Id, Other = a.Id })) continue;
            double fit = a.Units.Average(u => u.Strength);
            bool home = _s.Province(a.Location).Owner == _n.Id;
            if (fit < 0.55 || a.SupplyQuality < 0.4 && !home || home && fit < 0.8 && a.SupplyQuality > 0.8)
            {
                if (!home)
                    foreach (int rest in _s.Provinces.Where(x => x.Owner == _n.Id && x.Controller == _n.Id).Select(x => x.Id)
                                 .OrderBy(x => Politics.PoliticsModel.DistanceKm(_sim.Map, a.Location, x)).ThenBy(x => x).Take(3))
                        if (Try(new MoveArmyCommand { Nation = _n.Id, Army = a.Id, Province = rest })) break;
                continue;
            }
            if (MilitaryModel.HostileControl(_s, _n.Id, a.Location)) continue; // stay until the province falls
            double ours = MilitaryModel.ArmyPower(_sim, a);
            foreach (int goal in goals.Where(g => g != a.Location && !taken.Contains(g) && enemy.GetValueOrDefault(g) * p.AiAttackRatio <= ours)
                         .OrderBy(g => Politics.PoliticsModel.DistanceKm(_sim.Map, a.Location, g)).ThenBy(g => g).Take(5))
                if (Try(new MoveArmyCommand { Nation = _n.Id, Army = a.Id, Province = goal })) { taken.Add(goal); break; }
        }
    }

    /// <summary>Asks for all the land the war score buys once the goal is held or the war drags on; settles for a white peace when losing.</summary>
    private void Settle()
    {
        var p = MilitaryParams.For(_sim.Content);
        foreach (var w in _s.Military.Wars.Where(w => w.AttackerLeader == _n.Id || w.DefenderLeader == _n.Id).ToList())
        {
            int other = w.AttackerLeader == _n.Id ? w.DefenderLeader : w.AttackerLeader;
            double score = MilitaryModel.WarscoreFor(w, _n.Id), years = (_s.Clock.Date.DayNumber - w.StartDay) / 365.25;
            if (score > 0 && MilitaryAiSystem.Pressing(_sim, w, _n.Id, score, years)) continue;
            var terms = score > 0 ? MilitaryAiSystem.Demands(_sim, w, _n.Id, score + p.PeaceExhaustionWeight * _s.Nation(other).Military.WarExhaustion) : [];
            if (terms.Count == 0 && years > 1) terms = [new PeaceTerm { Kind = "white" }];
            if (terms.Count > 0) Try(new OfferPeaceCommand { Nation = _n.Id, War = w.Id, Terms = terms });
        }
    }

    // ---- Judging ----

    /// <summary>Scores the four players of each nation and seed against each other and checks the three questions of the release test.</summary>
    public static (List<StandInResult> Results, List<StandInCheck> Checks) Judge(ContentDatabase content, IEnumerable<StandInResult> raw)
    {
        double maxGrowth = content.Defines.GetDouble("stand_ins.max_conquest_growth"), margin = content.Defines.GetDouble("stand_ins.win_margin");
        var results = new List<StandInResult>();
        foreach (var g in raw.GroupBy(r => (r.Nation, r.Seed)).OrderBy(g => Array.IndexOf(Starts, g.Key.Nation)).ThenBy(g => g.Key.Seed))
        {
            double Of(double v, Func<StandInResult, double> f) => v / Math.Max(1e-12, g.Max(f));
            results.AddRange(g.OrderBy(r => Array.IndexOf(Strategies, r.Strategy)).Select(r => r with
            {
                Outcome = (Of(r.Power, x => x.Power) + Of(r.Income, x => x.Income) + Of(r.Approval, x => x.Approval)) / 3,
            }));
        }
        // Averaged over seeds, so one lucky war decides nothing.
        var average = results.GroupBy(r => (r.Nation, r.Strategy)).ToDictionary(g => g.Key, g => g.Average(r => r.Outcome));
        var nations = results.Select(r => r.Nation).Distinct().ToList();
        var ranks = nations.Select(n => (Nation: n, Order: Strategies.OrderByDescending(x => average.GetValueOrDefault((n, x))).ToArray())).ToList();
        bool Wins((string Nation, string[] Order) r, string x) => r.Order[0] == x && average[(r.Nation, x)] >= average.GetValueOrDefault((r.Nation, r.Order[1])) + margin;
        var always = Strategies.Where(x => ranks.All(r => Wins(r, x))).ToList();
        var idle = ranks.Where(r => r.Order[0] == "passive").Select(r => r.Nation).ToList();
        var runaway = results.Where(r => r.Strategy == "conqueror" && r.GdpShareStart > 0 && r.GdpShareEnd / r.GdpShareStart > maxGrowth).ToList();
        string table = string.Join("; ", ranks.Select(r => $"{r.Nation}: {string.Join(", ", r.Order.Select(x => FormattableString.Invariant($"{x} {average.GetValueOrDefault((r.Nation, x)):0.00}")))}"));
        return (results,
        [
            new("standins.no_single_best", always.Count == 0, table),
            new("standins.passive_never_best", idle.Count == 0, idle.Count == 0 ? "An active player beats a passive one from every start." : $"Doing nothing is best as {string.Join(", ", idle)}."),
            new("standins.no_snowball", runaway.Count == 0, runaway.Count == 0
                ? FormattableString.Invariant($"No conqueror multiplied its share of world GDP by more than {maxGrowth}.")
                : string.Join("; ", runaway.Select(r => FormattableString.Invariant($"{r.Nation} seed {r.Seed} ×{r.GdpShareEnd / r.GdpShareStart:0.0}")))),
        ]);
    }
}
