using System.Collections.Immutable;
using Meridian.Sim.Core;
using Meridian.Sim.Map;

namespace Meridian.Sim.Presentation;

/// <summary>
/// Lets a system add to what the client shows: top bar values, alerts and outliner sections.
/// Systems that implement it are picked up automatically by <see cref="SnapshotBuilder"/>.
/// Implementations only read the simulation; they run on the sim thread.
/// </summary>
public interface IPresentationSource
{
    /// <summary>Top bar values for the viewing nation (ctx.Nation, 0 = observer).</summary>
    IEnumerable<TopBarItem> TopBar(PresentationContext ctx) => Array.Empty<TopBarItem>();
    IEnumerable<Alert> Alerts(PresentationContext ctx) => Array.Empty<Alert>();
    IEnumerable<OutlinerSection> Outliner(PresentationContext ctx) => Array.Empty<OutlinerSection>();
}

/// <summary>What a presentation source is asked about. <see cref="MapVersion"/> changes whenever a province changes hands, so sources can cache map-derived figures.</summary>
public readonly record struct PresentationContext(Simulation Sim, int Nation, long MapVersion, long EconomyRevision);

/// <summary>
/// Builds <see cref="WorldSnapshot"/>s from a live simulation. Runs on the sim thread. Keeps no game state:
/// only caches (ledger, nation list) that it rebuilds when the map changes, and a log of recent command
/// rejections taken from the event bus for alerts.
/// </summary>
public sealed class SnapshotBuilder
{
    private readonly Simulation _sim;
    private readonly IPresentationSource[] _sources;
    private readonly List<(GameDate Date, CommandRejectedEvent Event)> _rejections = new();
    private readonly int _rejectedAlertDays;
    private WorldSnapshot? _last;
    private int _nextClaimExpiry = int.MaxValue;
    private long _dipRevision = -1;
    private long _corpRevision = -1;
    private long _milRevision = -1;
    private (long, int, int, int, long, int, long) _milKey;
    private ImmutableArray<double> _supply;
    private ImmutableArray<WarTargetRow> _targets = ImmutableArray<WarTargetRow>.Empty;
    private long _mapVersion;
    private long _tick;

    private readonly int? _viewer;

    public SnapshotBuilder(Simulation sim, int? viewer = null)
    {
        _viewer = viewer;
        _sim = sim;
        _rejectedAlertDays = sim.Content.Defines.GetInt("ui.rejected_command_alert_days");
        _sources = new IPresentationSource[] { new Ideas.IdeasSystem(), new Economy.EconomyPresentation(), new Trade.TradePresentation(), new Technology.TechPresentation(), new Ages.AgePresentation(), new Energy.EnergyPresentation(), new Politics.PoliticsPresentation(), new Diplomacy.DiplomacyPresentation(), new Military.MilitaryPresentation(), new Corporations.CorporationPresentation(), new CorePresentation() }
            .Concat(sim.Systems.OfType<IPresentationSource>()).DistinctBy(x => x.GetType()).ToArray();
        sim.Events.Subscribe<CommandRejectedEvent>(e => _rejections.Add((sim.State.Clock.Date, e)));
    }

    public WorldSnapshot Build(bool paused, int speed)
    {
        var s = _sim.State;
        int n = s.Provinces.Count;
        var owner = new int[n];
        var controller = new int[n];
        for (int i = 0; i < n; i++)
        {
            owner[i] = s.Provinces[i].Owner;
            controller[i] = s.Provinces[i].Controller;
        }

        bool mapChanged = _last is null || !owner.AsSpan().SequenceEqual(_last.ProvinceOwner.AsSpan())
                                         || !controller.AsSpan().SequenceEqual(_last.ProvinceController.AsSpan());
        // A formation changes colours, flags and labels without moving any border.
        bool identitiesChanged = !mapChanged && NationsChanged();
        if ((mapChanged || identitiesChanged) && _last is not null) _mapVersion++;

        var nations = mapChanged || identitiesChanged ? BuildNations(owner) : _last!.Nations;
        long rev = s.EconomyRevision;
        int player = _viewer ?? s.PlayerNation;
        bool econChanged = _last is null || rev != _last.EconomyRevision || player != _last.PlayerNation;
        var ledger = mapChanged || econChanged || nations != _last!.Nations ? BuildLedger(owner, nations) : _last.Ledger;
        var provinceEconomy = _last is null || rev != _last.EconomyRevision ? Economy.EconomyPresentation.Provinces(_sim) : _last.ProvinceEconomy;
        var playerEconomy = econChanged || mapChanged ? Economy.EconomyPresentation.Player(_sim, player) : _last!.PlayerEconomy;
        var market = econChanged || mapChanged ? Trade.TradePresentation.Market(_sim, player) : _last!.Market;
        var playerTrade = econChanged || mapChanged ? Trade.TradePresentation.Player(_sim, player) : _last!.PlayerTrade;
        var techTree = _last?.TechTree ?? Technology.TechPresentation.Tree(_sim);
        var techWorld = econChanged || mapChanged ? Technology.TechPresentation.World(_sim, player) : _last!.TechWorld;
        var playerTech = econChanged || mapChanged ? Technology.TechPresentation.Player(_sim, player) : _last!.PlayerTech;
        var energyWorld = econChanged || mapChanged ? Energy.EnergyPresentation.World(_sim) : _last!.EnergyWorld;
        var playerEnergy = econChanged || mapChanged ? Energy.EnergyPresentation.Player(_sim, player) : _last!.PlayerEnergy;
        var politicsWorld = econChanged || mapChanged ? Politics.PoliticsPresentation.World(_sim) : _last!.PoliticsWorld;
        var playerPolitics = econChanged || mapChanged ? Politics.PoliticsPresentation.Player(_sim, player) : _last!.PlayerPolitics;
        bool expired = s.Clock.Date.DayNumber >= _nextClaimExpiry;
        bool dipChanged = expired || econChanged || mapChanged || _dipRevision != _sim.State.Diplomacy.Revision;
        _dipRevision = _sim.State.Diplomacy.Revision;
        // The player breakdowns, treaty previews and map colors read the same bilateral opinions.
        using var opinions = dipChanged && player > 0 ? Diplomacy.DiplomacyModel.CacheOpinions(s) : null;
        var playerDiplomacy = dipChanged ? Diplomacy.DiplomacyPresentation.Player(_sim, player) : _last!.PlayerDiplomacy;
        var diplomacyWorld = dipChanged ? Diplomacy.DiplomacyPresentation.World(_sim, player) : _last!.DiplomacyWorld;
        var mw = s.Military;
        var milKey = (s.EconomyRevision, mw.NextWar, mw.Wars.Count, mw.Truces.Count, s.Diplomacy.Revision, player, _mapVersion);
        bool targetsChanged = expired || _last is null || milKey != _milKey;
        if (targetsChanged)
            _nextClaimExpiry = player > 0 ? s.Nation(player).Agency.Claims.Values.Where(day => day > s.Clock.Date.DayNumber)
                .DefaultIfEmpty(int.MaxValue).Min() : int.MaxValue;
        _milKey = milKey;
        var supply = econChanged || mapChanged || _supply.IsDefault ? Military.MilitaryPresentation.Supply(_sim, player) : _supply;
        _supply = supply;
        if (targetsChanged) _targets = Military.MilitaryPresentation.Targets(_sim, player);
        bool milChanged = targetsChanged || econChanged || mapChanged || _milRevision != mw.Revision || mw.Battles.Count > 0 || mw.Armies.Any(a => a.Path.Count > 0) || mw.Fleets.Any(f => f.Path.Count > 0);
        _milRevision = mw.Revision;
        var militaryWorld = milChanged || _last!.MilitaryWorld is null ? Military.MilitaryPresentation.World(_sim, supply, player) : _last.MilitaryWorld;
        var playerMilitary = milChanged ? Military.MilitaryPresentation.Player(_sim, player, _targets) : _last!.PlayerMilitary;

        bool corpChanged = econChanged || mapChanged || _corpRevision != s.Corporations.Revision || _last!.CorporationsWorld is null;
        _corpRevision = s.Corporations.Revision;
        var corporationsWorld = corpChanged ? Corporations.CorporationPresentation.World(_sim) : _last!.CorporationsWorld;
        var playerCorporations = corpChanged ? Corporations.CorporationPresentation.Player(_sim, player) : _last!.PlayerCorporations;

        var today = s.Clock.Date;
        _rejections.RemoveAll(r => today.DayNumber - r.Date.DayNumber > _rejectedAlertDays);

        var ctx = new PresentationContext(_sim, player, _mapVersion, rev);
        var snap = new WorldSnapshot
        {
            Strategy = Affairs.Folio.Build(_sim,player),
            FirstYear = player > 0 ? Ideas.FirstYear.Tasks(_sim, s.Nation(player)) : [],
            Industry = econChanged || mapChanged || _last?.Industry?.Revision != s.Industry.Revision ? Industry.IndustryDesk.Build(_sim, player) : _last!.Industry,
            Logistics = econChanged || mapChanged || mw.Battles.Count > 0 || _last?.Logistics?.Revision != s.Logistics.Revision ? Logistics.LogisticsDesk.Build(_sim, player) : _last!.Logistics,
            Finance = econChanged || _last?.Finance?.Revision != s.Finance.Revision ? Meridian.Sim.Finance.FinanceDesk.Build(_sim, player) : _last!.Finance,
            Ages = econChanged || mapChanged || _last?.Ages is null ? Ages.AgeDesk.Build(_sim, player, Ages.AgeDesk.LandNearby(_sim, player)) : _last.Ages,
            Cabinet = Cabinet.Briefing.Build(_sim,player,corpChanged ? null : _last?.Cabinet?.Sites),
            Formation = mapChanged || nations != _last!.Nations || player != _last.PlayerNation
                ? Politics.FormNationCommand.Option(_sim, player) : _last.Formation,
            Decisions = _viewer.HasValue ? System.Collections.Immutable.ImmutableDictionary<(int, string), Decision>.Empty : _sim.Ai.Snapshot(),
            Tick = ++_tick,
            Date = today,
            Paused = paused,
            Speed = speed,
            Finished = s.Clock.IsFinished,
            PlayerNation = player,
            ProvinceOwner = mapChanged ? ImmutableArray.Create(owner) : _last!.ProvinceOwner,
            ProvinceController = mapChanged ? ImmutableArray.Create(controller) : _last!.ProvinceController,
            MapVersion = _mapVersion,
            Nations = nations,
            Ledger = ledger,
            EconomyRevision = rev,
            ProvinceEconomy = provinceEconomy,
            Urban = _last is null || rev != _last.EconomyRevision || mapChanged
                ? UrbanView.Build(_sim.Map, provinceEconomy, owner,
                    energyWorld is { Shortfall.IsDefault: false } ew ? ew.Shortfall : null, _sim.Content.Defines)
                : _last.Urban,
            PlayerEconomy = playerEconomy,
            ClimateRisks = econChanged || mapChanged ? EnvironmentModel.ClimateRisk.Build(_sim) : _last!.ClimateRisks,
            Crises = econChanged || mapChanged ? EnvironmentModel.CrisisView.Build(_sim, player) : _last!.Crises,
            Market = market,
            PlayerTrade = playerTrade,
            Workforce = econChanged || mapChanged ? Trade.WorkforceView.Build(_sim, player) : _last!.Workforce,
            TechTree = techTree,
            TechWorld = techWorld,
            PlayerTech = playerTech,
            EnergyWorld = energyWorld,
            PlayerEnergy = playerEnergy,
            ClimateResponse = econChanged || mapChanged ? EnvironmentModel.ResponseView.Build(_sim, player) : _last!.ClimateResponse,
            PoliticsWorld = politicsWorld,
            PlayerPolitics = playerPolitics,
            DiplomacyWorld = diplomacyWorld,
            PlayerDiplomacy = playerDiplomacy,
            Intelligence = dipChanged ? Intelligence.IntelView.Build(_sim, player) : _last!.Intelligence,
            Strategic = dipChanged ? Deterrence.StrategicView.Build(_sim, player) : _last!.Strategic,
            IntelReport = player > 0 ? s.Nation(player).Agency.Report : "",
            IntelMap = dipChanged || _last!.IntelMap is null ? Intelligence.IntelMap.Build(_sim, player) : _last.IntelMap,
            MilitaryWorld = militaryWorld,
            PlayerMilitary = playerMilitary,
            CorporationsWorld = corporationsWorld,
            PlayerCorporations = playerCorporations,
            PlayerIdeas = econChanged || mapChanged || _last!.PlayerIdeas is null || player != _last.PlayerNation ? Ideas.PlayerIdeas.Build(_sim, player) : _last.PlayerIdeas,
            PlayerFocus = econChanged || mapChanged || _last!.PlayerFocus is null || player != _last.PlayerNation ? Ideas.PlayerFocus.Build(_sim, player) : _last.PlayerFocus,
            PlayerAmbitions = econChanged || mapChanged || _last!.PlayerAmbitions is null || player != _last.PlayerNation ? Ideas.PlayerAmbitions.Build(_sim, player) : _last.PlayerAmbitions,
            TopBar = _sources.SelectMany(src => src.TopBar(ctx)).Select(item =>
                item.Key == "legitimacy" && playerPolitics != null
                    ? item with { Breakdown = playerPolitics.LegitimacyBreakdown } : item).ToImmutableArray(),
            Alerts = AlertRanking.Rank(_sim, player, _sources.SelectMany(src => src.Alerts(ctx)).Concat(Deterrence.StrategicView.Alerts(s, player)).Concat(RejectionAlerts())),
            Outliner = _sources.SelectMany(src => src.Outliner(ctx)).ToImmutableArray(),
        };
        _last = snap;
        return snap;
    }

    private bool NationsChanged()
    {
        var prev = _last!.Nations;
        var s = _sim.State;
        if (prev.Length != s.Nations.Count) return true;
        for (int i = 0; i < prev.Length; i++)
        {
            var a = prev[i];
            var b = s.Nations[i];
            if (a.Name != b.Name || a.Color != b.Color || a.Exists != b.Exists || a.Capital != b.Capital || a.Status != b.Status || !ReferenceEquals(a.Flag, b.Flag))
                return true;
        }
        return false;
    }

    private ImmutableArray<NationSnapshot> BuildNations(int[] owner)
    {
        var s = _sim.State;
        var map = _sim.Map;
        var count = new int[s.Nations.Count + 1];
        var area = new double[s.Nations.Count + 1];
        for (int i = 0; i < owner.Length; i++)
        {
            count[owner[i]]++;
            area[owner[i]] += map.Provinces[i].AreaKm2;
        }
        return s.Nations.Select(x => new NationSnapshot(x.Id, x.Name, x.Adjective, x.Color, x.Flag, x.Capital, x.Status, x.Exists,
            count[x.Id], (long)area[x.Id])).ToImmutableArray();
    }

    private ImmutableArray<LedgerNationRow> BuildLedger(int[] owner, ImmutableArray<NationSnapshot> nations)
    {
        var map = _sim.Map;
        var coastal = new int[nations.Length + 1];
        for (int i = 0; i < owner.Length; i++)
            if (map.Provinces[i].Coastal) coastal[owner[i]]++;
        return nations.Where(x => x.Exists).Select(x =>
        {
            var cap = x.Capital > 0 ? map.Province(x.Capital) : null;
            var continent = cap is null ? "" : map.Continent(map.Region(map.Area(cap.Area).Region).Continent).Name;
            var e = _sim.State.Nation(x.Id).Economy;
            var p = Economy.EconomyParams.For(_sim.Content);
            var nt = _sim.State.Nation(x.Id).Tech;
            var eras = Technology.TechCatalog.For(_sim.Content).Eras;
            return new LedgerNationRow(x.Id, x.Name, x.Provinces, x.AreaKm2, coastal[x.Id], cap?.Name ?? "", continent,
                e.Population, e.Gdp, e.GdpPerCapita, e.Tier, Ideas.AutomatedPaths.TierName(p, _sim.State.Nation(x.Id), _sim.Content), e.Stability, p.RatingNames[e.Rating], e.Rating,
                nt.Era, eras[Math.Min(nt.Era, eras.Count - 1)].Name, nt.KnownCount);
        }).ToImmutableArray();
    }

    private IEnumerable<Alert> RejectionAlerts()
    {
        foreach (var (date, e) in _rejections)
            yield return new Alert($"command_rejected:{e.Sequence}", AlertSeverity.Warning, "Order refused",
                $"{date}: {e.CommandType} was refused. {e.Reason}");
    }
}

/// <summary>Presentation for what exists from Phase 2: territory figures, the nation outliner entry and basic alerts.</summary>
internal sealed class CorePresentation : IPresentationSource
{
    private (int Nation, long MapVersion) _cachedFor = (-1, -1);
    private TopBarItem[] _cached = Array.Empty<TopBarItem>();

    public IEnumerable<TopBarItem> TopBar(PresentationContext ctx)
    {
        if (ctx.Nation > 0)
        {
            var n = ctx.Sim.State.Nation(ctx.Nation);
            var reserves = n.Military;
            return new TopBarItem[]
            {
                new("legitimacy", "Legitimacy", n.Politics.Legitimacy, null, Hint: "Government legitimacy out of 100. Open Politics for leadership and factions."),
                new("manpower", "Manpower", reserves.Manpower, new Breakdown("Manpower available", reserves.Manpower, "N0",
                    [new("Capacity", reserves.ManpowerMax), new("Below capacity", reserves.Manpower - reserves.ManpowerMax)]))
            };
        }
        if (_cachedFor != (ctx.Nation, ctx.MapVersion))
        {
            _cached = BuildTopBar(ctx.Sim, ctx.Nation).ToArray();
            _cachedFor = (ctx.Nation, ctx.MapVersion);
        }
        return _cached;
    }

    private static IEnumerable<TopBarItem> BuildTopBar(Simulation sim, int nation)
    {
        var map = sim.Map;
        var s = sim.State;
        var provinces = new List<ProvinceDef>();
        foreach (var p in s.Provinces)
            if (nation == 0 ? p.Owner != 0 : p.Owner == nation) provinces.Add(map.Province(p.Id));

        if (nation == 0)
        {
            int alive = s.Nations.Count(x => x.Exists);
            yield return new TopBarItem("nations", "Nations", alive, new Breakdown("Nations", alive, "N0",
                s.Nations.Where(x => x.Exists).GroupBy(x => x.Status).OrderBy(g => g.Key, StringComparer.Ordinal)
                    .Select(g => new BreakdownLine(Capitalize(g.Key), g.Count())).ToImmutableArray()));
        }

        if (nation != 0) yield break; // a nation's own figures come from the economy; its province count is in the ledger
        yield return new TopBarItem("provinces", "Provinces", provinces.Count, new Breakdown("Provinces", provinces.Count, "N0",
            provinces.GroupBy(p => map.Region(map.Area(p.Area).Region).Continent).OrderBy(g => g.Key)
                .Select(g => new BreakdownLine(map.Continent(g.Key).Name, g.Count())).ToImmutableArray()));

    }

    public IEnumerable<Alert> Alerts(PresentationContext ctx)
    {
        var (sim, nation) = (ctx.Sim, ctx.Nation);
        if (nation == 0)
        {
            yield return new Alert("observer", AlertSeverity.Opportunity, "No nation chosen",
                "You are observing. Select a province and press \"Play as\" to lead its nation.");
            yield break;
        }
        var n = sim.State.Nation(nation);
        var hit = sim.State.Provinces.Where(p => p.Owner == nation && p.Weather.Event != EnvironmentModel.WeatherEvent.None)
            .MaxBy(p => p.Weather.Damage);
        if (hit != null)
        {
            string kindName = hit.Weather.Event == EnvironmentModel.WeatherEvent.FlashFlood ? "Flash flood" : hit.Weather.Event.ToString();
            yield return new Alert($"weather:{hit.Id}:{sim.State.Clock.Date.Year}:{sim.State.Clock.Date.Month}",
                AlertSeverity.Warning, kindName,
                $"{sim.Map.Province(hit.Id).Name} lost {hit.Weather.Damage:P1} infrastructure. Inspect the Risk map for other affected provinces.",
                TargetProvince: hit.Id);
        }
        foreach (var (kind, months) in n.Crises.Months)
            yield return new Alert($"crisis:{nation}:{kind}", AlertSeverity.Warning,
                EnvironmentModel.CrisisView.Title(kind), $"{months} month{(months == 1 ? "" : "s")} remaining. Open Climate for impacts and relief options.");
        if (n.Agency.Group is { } group)
            yield return new Alert("movement", AlertSeverity.Warning, group.Kind,
                $"{group.Units} units in {sim.Map.Province(group.Province).Name}. Respond in Diplomacy → Intelligence.",
                TargetProvince: group.Province);
        if (n.Status == "transitional")
            yield return new Alert("transitional", AlertSeverity.Info, "Transitional administration",
                $"{n.Name} is governed by a transitional administration.", TargetProvince: n.Capital);
    }

    public IEnumerable<OutlinerSection> Outliner(PresentationContext ctx)
    {
        var (sim, nation) = (ctx.Sim, ctx.Nation);
        var entries = ImmutableArray<OutlinerEntry>.Empty;
        if (nation != 0)
        {
            var n = sim.State.Nation(nation);
            if (n.Capital > 0) entries = entries.Add(new OutlinerEntry("Capital", sim.Map.Province(n.Capital).Name, n.Capital));
        }
        yield return new OutlinerSection("nation", "Nation", entries);
        if (nation > 0)
        {
            var agency = sim.State.Nation(nation).Agency;
            var operations = ImmutableArray.CreateBuilder<OutlinerEntry>();
            if (agency.Focus > 0)
            {
                var target = sim.State.Nation(agency.Focus);
                operations.Add(new("Network", target.Name, target.Capital));
            }
            if (agency.Group is { } group)
                operations.Add(new(group.Kind, sim.Map.Province(group.Province).Name, group.Province));
            yield return new("operations", "Intelligence", operations.ToImmutable());
        }
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
