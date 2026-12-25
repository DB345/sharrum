using System.Collections.Generic;
using System.Linq;
using Godot;
using Meridian.Client.Ui;
using Meridian.Sim;
using Meridian.Sim.Content;
using Meridian.Sim.EnvironmentModel;
using Meridian.Sim.Map;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

/// <summary>What each map mode paints a province.</summary>
public partial class MapView
{
    public Color ProvinceColor(int provinceId)
    {
        var ink = ProvinceInk(provinceId);
        return Mode is MapMode.Terrain or MapMode.Climate or MapMode.Elevation or MapMode.Risk or
            MapMode.Resources or MapMode.Blocs or MapMode.Government or MapMode.Corporate or
            MapMode.Regions or MapMode.Continents ? Category(ink) : ink;
    }

    private Color ProvinceInk(int provinceId)
    {
        var p = _mapData.Province(provinceId);
        switch (Mode)
        {
            case MapMode.Terrain:
                if (IsDrowned(provinceId)) return Drowned;
                var cover = _snap.ClimateRisks[provinceId - 1].Cover ?? p.Terrain;
                return DefColor("client.terrain_colors." + cover.ToString().ToLowerInvariant());
            case MapMode.Risk:
                var risk = _snap.ClimateRisks[provinceId - 1];
                var h = risk.Hazards;
                if (risk.Event == WeatherEvent.Hurricane) return MapPalette.Hurricane;
                if (risk.Event == WeatherEvent.Storm) return MapPalette.Storm;
                if (risk.Event == WeatherEvent.FlashFlood) return MapPalette.FlashFlood;
                if (risk.DroughtLoss > 0) return MapPalette.DrySpell;
                if (h == Exposure.Flooded) return MapPalette.Flooded;
                if (h.HasFlag(Exposure.Walls)) return MapPalette.SeaWall;
                if (h.HasFlag(Exposure.Coast)) return MapPalette.CoastalRisk;
                if (h.HasFlag(Exposure.Drought)) return MapPalette.Drought;
                return (h.HasFlag(Exposure.Heat) ? MapPalette.Heat : MapPalette.LowRisk);
            case MapMode.Climate:
                return DefColor("client.climate_colors." + p.Climate.ToString().ToLowerInvariant());
            case MapMode.Elevation:
                return DefColor("client.elevation_colors." + p.Elevation.ToString().ToLowerInvariant());
            case MapMode.Economy:
            {
                var e = _snap.ProvinceEconomy;
                double pop = e.Population[provinceId - 1];
                return pop <= 0 ? Colors.Gray : Gradient("client.economy_colors", LogPosition("client.economy_range", e.Gdp[provinceId - 1] * 1e9 / pop));
            }
            case MapMode.Development:
            {
                var e = _snap.ProvinceEconomy;
                int i = provinceId - 1;
                return Gradient("client.development_colors", LogPosition("client.development_range", (e.Infrastructure[i] + e.Industry[i] + e.HumanCapital[i]) / 3));
            }
            case MapMode.Population:
                return Gradient("client.population_colors", LogPosition("client.population_range", _snap.ProvinceEconomy.Population[provinceId - 1] / System.Math.Max(1, p.AreaKm2)));
            case MapMode.Resources:
                return ResourceColor(provinceId);
            case MapMode.Technology:
            {
                int holder = OwnerOf(provinceId);
                var tw = _snap.TechWorld;
                if (holder == 0 || tw is null || _snap.TechTree is null) return Colors.Gray;
                // Relative to the world leader, so the spread stays visible in every era.
                return Gradient("client.technology_colors", (double)tw.NationTechs[holder] / System.Math.Max(1, tw.NationTechs.Max()));
            }
            case MapMode.Power:
            {
                int holder = OwnerOf(provinceId);
                var ew = _snap.EnergyWorld;
                if (holder == 0 || ew is null || ew.PriceIndex[holder] <= 0) return Colors.Gray;
                if (ew.Shortfall[holder] > 0.01) return ExceptionInk("power_blackout");
                // Price relative to the nation's own 1999 price: green cheaper, red dearer.
                return Gradient("client.power_colors", LogPosition("client.power_range", ew.PriceIndex[holder]));
            }
            case MapMode.Government:
            {
                int holder = OwnerOf(provinceId);
                var pw = _snap.PoliticsWorld;
                if (holder == 0 || pw is null || holder >= pw.Government.Length || pw.Government[holder] < 0) return Colors.Gray;
                return new Color(pw.Governments[pw.Government[holder]].Color);
            }
            case MapMode.Corporate:
            {
                // The sector colour of the most influential corporation, brighter with more influence; captured states glow red.
                int holder = OwnerOf(provinceId);
                var cw = _snap.CorporationsWorld;
                _drawnCorporate = cw;
                var empty = DefColor("client.corporate_empty_color");
                if (holder == 0 || cw is null || holder >= cw.TopCorp.Length || cw.TopCorp[holder] == 0) return empty;
                int corp = cw.CapturedBy[holder] != 0 ? cw.CapturedBy[holder] : cw.TopCorp[holder];
                var row = cw.Corporations.FirstOrDefault(c => c.Id == corp);
                if (row is null) return empty;
                var col = empty.Lerp(new Color(cw.Sectors[row.Sector].Color), (float)System.Math.Clamp(0.25 + cw.TopInfluence[holder] / 80, 0, 1));
                if (!cw.ClientOf.IsDefaultOrEmpty && holder < cw.ClientOf.Length && cw.ClientOf[holder] != 0) return col.Lerp(DefColor("client.corporate_client_color"), 0.7f);
                return cw.CapturedBy[holder] != 0 ? col.Lerp(DefColor("client.corporate_capture_color"), 0.45f) : col;
            }
            case MapMode.Separatism:
            {
                var pw = _snap.PoliticsWorld;
                if (OwnerOf(provinceId) == 0 || pw is null) return Colors.Gray;
                double sep = pw.Separatism[provinceId - 1];
                return sep >= pw.RebellionThreshold ? ExceptionInk("separatism_rebellion") : Gradient("client.separatism_colors", sep / pw.RebellionThreshold);
            }
            case MapMode.Opinion:
            {
                int holder = OwnerOf(provinceId);
                var dw = _snap.DiplomacyWorld;
                if (holder == 0 || dw is null || _snap.PlayerNation == 0) return Colors.Gray;
                if (holder == _snap.PlayerNation) return RelationInk(7);
                // how they see us, -200..+200
                return Gradient("client.opinion_colors", (dw.OpinionOfPlayer[holder] + 200) / 400);
            }
            case MapMode.Relations:
            {
                int holder = OwnerOf(provinceId);
                var dw = _snap.DiplomacyWorld;
                if (holder == 0 || dw is null) return Colors.Gray;
                var c = RelationInk(dw.Relation[holder]);
                return dw.Unrecognized[holder] || dw.Sanctioned[holder] ? c.Darkened(0.45f) : c;
            }
            case MapMode.Blocs:
            {
                int holder = OwnerOf(provinceId);
                var dw = _snap.DiplomacyWorld;
                if (holder == 0 || dw is null) return Colors.Gray;
                var arr = BlocKind == 0 ? dw.AllianceBloc : BlocKind == 1 ? dw.EconomicBloc : dw.RegionalBloc;
                int bloc = arr[holder];
                var row = bloc == 0 ? null : dw.Blocs.FirstOrDefault(b => b.Id == bloc);
                return row is null ? DefColor("client.bloc_none_color") : new Color(row.Color);
            }
            case MapMode.Supply:
            {
                var mw = Contacts;
                if (OwnerOf(provinceId) == 0 || mw is null || mw.Supply.Length < provinceId) return Colors.Gray;
                return Gradient("client.supply_colors", LogPosition("client.supply_range", mw.Supply[provinceId - 1]));
            }
            case MapMode.Air:
            {
                // Our air superiority over each region (red: the enemy rules the sky, blue: we do); patrolled and quiet regions; bombed provinces glow.
                if (OwnerOf(provinceId) == 0) return Colors.Gray;
                int region = _mapData.Area(_mapData.Province(provinceId).Area).Region;
                var air = _snap.PlayerMilitary?.Air;
                Color c;
                if (air is null || region < 1 || region > air.RegionSuperiority.Length) c = DefColor("client.air_none_color");
                else if (air.RegionSuperiority[region - 1] >= 0) c = Gradient("client.air_colors", air.RegionSuperiority[region - 1]);
                else c = air.RegionPatrolled[region - 1] ? DefColor("client.air_presence_color") : DefColor("client.air_none_color");
                if (_bombs.TryGetValue(provinceId, out var dmg)) c = c.Lerp(DefColor("client.bomb_color"), (float)System.Math.Clamp(0.3 + dmg * 1.4, 0, 0.9));
                return c;
            }
            case MapMode.Deterrence:
            {
                int holder = OwnerOf(provinceId);
                if (holder == 0) return Colors.Gray;
                var mark = Ui.DeterrenceIcons.Of(_snap.Strategic?.Rows.FirstOrDefault(r => r.Nation == holder));
                // Nations without a deterrent stay muted so the armed states stand out.
                return mark == Ui.DeterrenceMark.None ? PoliticalInk(holder).Lerp(MapPalette.NoDeterrent, 0.72f)
                    : Ui.DeterrenceIcons.Colour(mark).Darkened(0.12f);
            }
            case MapMode.Intelligence:
                return IntelColour(provinceId);
            case MapMode.Regions:
            case MapMode.Continents:
                return Palette(GroupOf(provinceId), Mode == MapMode.Regions ? 0.55f : 0.45f);
            default:
                var owner = OwnerOf(provinceId);
                if (IsDrowned(provinceId)) return owner == 0 ? Drowned : Drowned.Lerp(PoliticalInk(owner), 0.18f);
                return owner == 0 ? Colors.Gray : PoliticalInk(owner);
        }
    }

    /// <summary>Distinct, stable colours for numbered groups (golden-angle hues).</summary>
    private static Color Palette(int i, float saturation)
        => Color.FromHsv((i * 0.6180339f) % 1f, saturation, 0.55f + 0.3f * ((i * 7) % 3) / 2f);
}
