using System;
using System.Linq;
using Meridian.Client.Ui;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

public partial class Main
{
    // Read from the same snapshot and owner indexes used in MapView.ProvinceColor.
    private TooltipContent? MapTooltip(int id)
    {
        if (id <= 0 || _snap is not { } s) return null;
        var p = _mapData.Province(id);
        int i = id - 1, n = s.ProvinceOwner[i];
        if (n <= 0) return $"{p.Name}  ·  Unowned";
        var owner = s.Nation(n);
        var region = _mapData.RegionOf(p);
        var title = $"{p.Name}  ·  {owner.Name}\n";
        if (_map.Contacts?.Battles.FirstOrDefault(b => b.Province == id) is { } battle)
            title += $"Battle · {battle.Hours} hours · Attack / Defence\nUnits {battle.AttackerUnits} / {battle.DefenderUnits}   Rolls {battle.AttackerDice} / {battle.DefenderDice}\n" +
                $"Morale {battle.AttackerMorale:P0} / {battle.DefenderMorale:P0}   Break at {battle.BreakPoint:P0}\nPower {battle.AttackingPower:0.#} / {battle.DefendingPower:0.#}   Units lost {battle.AttackerLosses:0.##} / {battle.DefenderLosses:0.##}\n";
        if (_orderTip != null) title += _orderTip + "\n";
        var e = s.ProvinceEconomy;
        var risk = s.ClimateRisks[i];
        var dw = s.DiplomacyWorld;
        string missing = "No current report";
        switch (_map.Mode)
        {
            case MapMode.Political:
                int c = s.ProvinceController.IsDefault ? 0 : s.ProvinceController[i];
                return title + (c > 0 && c != n ? $"Controlled by {s.Nation(c).Name}\n" : "") +
                    (owner.Capital == id ? "National capital  ·  " : "") + $"{p.AreaKm2:N0} km²\n" +
                    (_map.InSight(id) ? _map.Conditions(id) : "Outside reconnaissance range");
            case MapMode.Terrain:
                return title + $"Ground cover  {risk.Cover ?? p.Terrain}\nTerrain  {p.Terrain}  ·  {p.Elevation}\n{_map.Conditions(id)}";
            case MapMode.Climate:
                return title + $"Climate zone  {p.Climate}\n{_map.Conditions(id)}";
            case MapMode.Risk:
                return title + $"{_map.Conditions(id)}\nExposure  {risk.Hazards}  ·  Event  {risk.Event}\nHeat productivity  {risk.HeatFactor:P1}    Harvest  {risk.HarvestFactor:P1}";
            case MapMode.Elevation:
                return title + $"{p.Elevation}  ·  {p.Terrain}" + (p.Coastal ? "  ·  Coastal" : "");
            case MapMode.Regions:
                return title + $"Region  {region.Name}\nArea  {_mapData.Area(p.Area).Name}";
            case MapMode.Continents:
                return title + $"Continent  {_mapData.ContinentOf(p).Name}\nRegion  {region.Name}";
            case MapMode.Economy:
            case MapMode.Development:
            case MapMode.Population:
                string measure = _map.Mode switch
                {
                    MapMode.Development => $"Mean development  {(e.Infrastructure[i]+e.Industry[i]+e.HumanCapital[i])/3:N2}",
                    MapMode.Population => $"Density  {e.Population[i]/Math.Max(1,p.AreaKm2):N2} people/km²",
                    _ => e.Population[i] > 0 ? $"GDP per person  ${e.Gdp[i]*1e9/e.Population[i]:N0}" : "No resident population",
                };
                return new TooltipContent(title + measure + "\n" + ProvinceEconomyText(s,id), FigureDetails.Province(e,id,p.Name));
            case MapMode.Resources:
                if (s.Market is not { } market) return title + missing;
                var good = _map.ResourceGood;
                var deposits = market.Deposits.Where(d => d.Province == id && (good < 0 || d.Good == good))
                    .OrderByDescending(d => d.Capacity)
                    .Select(d => $"{market.Goods[d.Good].Name}  {d.Capacity:N1} / {d.Potential:N1} worked per year");
                return title + string.Join("\n", deposits.DefaultIfEmpty(good < 0 ? "No deposits" : $"No {market.Goods[good].Name} deposit")) + "\nO cycles goods";
            case MapMode.Technology:
                return title + (s.TechWorld is { } t ? $"Known technologies  {t.NationTechs[n]}\nWorld leader  {t.NationTechs.Max()}" : missing);
            case MapMode.Power:
                return title + (s.EnergyWorld is { } power && power.PriceIndex[n] > 0
                    ? $"Price vs. 1999  {power.PriceIndex[n]:P0}\nShortfall  {power.Shortfall[n]:P1}" : missing);
            case MapMode.Government:
                var government = PoliticsText(s,n,id);
                return title + (government.Length > 0 ? government.Trim() : missing);
            case MapMode.Separatism:
                if (s.PoliticsWorld is not { } pol) return title + missing;
                return title + $"Separatism  {pol.Separatism[i]:N1}  ·  Rebellion threshold  {pol.RebellionThreshold:N1}" +
                    (pol.Separatism[i] >= pol.RebellionThreshold ? "\nOpen rebellion" : "");
            case MapMode.Opinion:
            case MapMode.Relations:
                if (s.PlayerNation == 0) return title + "Choose a nation to see bilateral relations.";
                if (s.PlayerNation == n) return title + "Your nation";
                return title + (dw == null ? missing : DiplomacyText(s,n).Trim());
            case MapMode.Blocs:
                if (dw == null) return title + missing;
                int bloc = (_map.BlocKind == 0 ? dw.AllianceBloc : _map.BlocKind == 1 ? dw.EconomicBloc : dw.RegionalBloc)[n];
                var group = dw.Blocs.FirstOrDefault(b => b.Id == bloc);
                return title + _map.BlocKindName + "\n" + (group == null ? "No membership" : $"{group.Name}  ·  {group.Members.Length} members");
            case MapMode.Supply:
                return title + (_map.Contacts is { } world && world.Supply.Length > i
                    ? $"Supply limit  {world.Supply[i]:N1} units\nExcess units risk attrition." : missing);
            case MapMode.Air:
                var air = s.PlayerMilitary?.Air;
                int r = region.Id - 1;
                string sky = air == null || r < 0 || r >= air.RegionSuperiority.Length ? missing :
                    air.RegionSuperiority[r] >= 0 ? $"Our air superiority  {air.RegionSuperiority[r]:P0}" :
                    air.RegionPatrolled[r] ? "Patrolled" : "No patrol";
                return title + region.Name + "  ·  " + sky + _map.BombReport(id);
            case MapMode.Corporate:
                if (s.CorporationsWorld is not { } firms || n >= firms.TopCorp.Length || firms.TopCorp[n] == 0)
                    return title + "No corporate presence";
                bool captured = firms.CapturedBy[n] != 0;
                var firm = firms.Corporations.FirstOrDefault(f => f.Id == (captured ? firms.CapturedBy[n] : firms.TopCorp[n]));
                bool client = !firms.ClientOf.IsDefaultOrEmpty && n < firms.ClientOf.Length && firms.ClientOf[n] != 0;
                return title + (firm == null ? missing : $"{firm.Name}  ·  {firms.Sectors[firm.Sector].Name}\nLeading influence  {firms.TopInfluence[n]:N1}" +
                    (client ? "  ·  Client state" : captured ? "  ·  Captured state" : ""));
            case MapMode.Deterrence:
                var status = s.Strategic?.Rows.FirstOrDefault(x => x.Nation == n);
                return title + (status == null ? "No public program" : $"Public deterrence tier  {status.Tier}");
            case MapMode.Intelligence:
                if (s.IntelMap is not { } intel) return title + missing;
                string report = intel.Nation == 0 ? "Observer" : n == intel.Nation ? (intel.Defense ? "Counterintelligence active" : "Home territory") :
                    $"Network  {(n < intel.Network.Length ? intel.Network[n] : 0)} / {intel.Required} months";
                return title + report + (intel.Focus == n ? "  ·  Building" : "") +
                    (intel.Claims.Contains(n) ? "\nClaim held" : "") + (intel.ClaimedBy.Contains(n) ? "\nAgents exposed" : "") +
                    (intel.Disrupted.Contains(n) ? "\nNuclear command disrupted" : "");
            default: return title + missing;
        }
    }
}
