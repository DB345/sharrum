using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Meridian.Client.Ui;
using Meridian.Sim;
using Meridian.Sim.Commands;
using Meridian.Sim.Corporations;
using Meridian.Sim.Content;
using Meridian.Sim.Economy;
using Meridian.Sim.Map;
using Meridian.Sim.Military;
using Meridian.Sim.Presentation;
using Meridian.Sim.Runtime;

namespace Meridian.Client;

/// <summary>The province panel: what a province is, and what can be done there.</summary>
public partial class Main
{
    private static string ProvinceEconomyText(WorldSnapshot snap, int id)
    {
        var e = snap.ProvinceEconomy;
        int i = id - 1;
        double pop = e.Population[i];
        return $"Population: {EconomyPresentation.People(pop)}\n" +
               $"GDP: {EconomyPresentation.Money(e.Gdp[i])}" + (pop > 0 ? $" ({e.Gdp[i] * 1e9 / pop:N0} $ per person)" : "") + "\n" +
               $"Development: infrastructure {e.Infrastructure[i]:N1}, industry {e.Industry[i]:N1}, human capital {e.HumanCapital[i]:N1}";
    }

    private static readonly string[] TrackNames = { "Infrastructure", "Industry", "Human capital" };
    private static readonly string[] TrackHelp =
    {
        "Supply limit, trade efficiency and movement; also lifts industry and services that outgrow it.",
        "Manufacturing output.",
        "Services output, research and, at high levels, the tech sector.",
    };

    private void BuildInvestButtons(WorldSnapshot snap, int id)
    {
        foreach (var c in _investBox.GetChildren()) c.QueueFree();
        var pe = snap.PlayerEconomy;
        if (pe is null || snap.ProvinceOwner[id - 1] != pe.Nation) return;
        _investBox.AddChild(new Label { Text = "Invest (treasury and development fund):" });
        double available = pe.Treasury + pe.DevelopmentFund;
        for (int t = 0; t < 3; t++)
        {
            double cost = pe.InvestCost(id, t);
            var b = new Button
            {
                Text = $"+1 {TrackNames[t]}: {EconomyPresentation.Money(cost)}",
                Disabled = cost > available,
                FocusMode = Control.FocusModeEnum.None,
                Alignment = HorizontalAlignment.Left,
            };
            var track = (DevTrack)t;
            int nation = pe.Nation;
            b.Pressed += () => Issue(new InvestCommand { Nation = nation, Province = id, Track = track });
            string help = TrackHelp[t];
            Tooltips.Attach(b, () => $"{help}\nCost rises with the level and with rough terrain." +
                                    (cost > available ? $"\nWe have {EconomyPresentation.Money(available)}." : ""));
            _investBox.AddChild(b);
        }
    }

    private void RefreshProvincePanel()
    {
        var snap = _snap!;
        int id = _selected;
        _conditions.Text = _map.Conditions(id) + (_map.InSight(id) ? "" : "   ·   Outside reconnaissance range");
        _cityStage.Visible = _map.InSight(id);
        if (_cityStage.Visible) _map.InspectCity(_cityStage, id);
        var key = (id, snap.EconomyRevision, snap.MapVersion, snap.PlayerNation);
        if (key == _panelKey) return;
        _panelKey = key;
        var m = _mapData;
        var p = m.Province(id);
        var owner = snap.Nation(snap.ProvinceOwner[id - 1]);
        var controller = snap.Nation(snap.ProvinceController[id - 1]);
        var area = m.Area(p.Area);
        var region = m.Region(area.Region);
        var continent = m.Continent(region.Continent);
        _provinceTitle.Text = p.Name;
        _relations.Visible = snap.PlayerNation > 0 && owner.Id != snap.PlayerNation && !snap.Finished;
        _relations.Text = $"Diplomacy & war · {owner.Name}";
        _relations.ClipText = true;
        _prospect.Visible=_relations.Visible;
        _flags.Show(_flag, owner);
        _provinceBody.Text = Facts(
            $"Owner: {owner.Name}{(owner.Status == "transitional" ? " (transitional administration)" : "")}\n" +
            $"Controller: {controller.Name}\n" +
            (owner.Capital == id ? "Capital of " + owner.Name + "\n" : "") +
            PoliticsText(snap, owner.Id, id) + DiplomacyText(snap, owner.Id) +
            $"Terrain: {p.Terrain}   Climate: {p.Climate}   Elevation: {p.Elevation}\n" +
            $"Coastal: {(p.Coastal ? "yes, on " + string.Join(", ", p.SeaNeighbors.Select(z => m.SeaZone(z).Name)) : "no")}\n" +
            $"Size: {p.AreaKm2:N0} km²\n" +
            $"Area: {area.Name}\nRegion: {region.Name}\nContinent: {continent.Name}\n" +
            $"Neighbours: {p.Neighbors.Count} by land" + (p.Straits.Count > 0 ? $", {p.Straits.Count} across straits" : "") + "\n\n" +
            ProvinceEconomyText(snap, id) + DepositText(snap, id));
        BuildInvestButtons(snap, id);
        _playAs.Disabled = snap.Finished;
        _playAs.Text = snap.PlayerNation == owner.Id ? "Stop playing (observe)" : $"Play as {owner.Name}";
        _provincePanel.ResetSize();
    }

    /// <summary>
    /// Sets "Key: value" lines as a fact sheet: the key muted, the value bright, a blank line as a section break.
    /// Several facts on one line (separated by three spaces) each get a line of their own.
    /// </summary>
    /// <summary>
    /// The tour card sits bottom centre; when an open panel reaches down to it, it moves to whichever bottom corner is
    /// clear (it stays centred if neither is, being the guide the player is following).
    /// </summary>
    private Vector2 TutorialPlace(Vector2 size)
    {
        var v = GetViewportRect().Size;
        float y = v.Y - size.Y - 96;
        var open = new Control[] { _ledger, _budget, _trade, _tech, _energy, _corporations, _politics, _diplomacy, _military }
            .Where(p => p.Visible).Select(p => new Rect2(p.Position, p.Size).Grow(6)).ToList();
        foreach (float x in new[] { (v.X - size.X) / 2, 12, _outliner.Position.X - size.X - 12 })
            if (!open.Any(r => r.Intersects(new Rect2(x, y, size.X, size.Y))))
                return new Vector2(Mathf.Round(x), y);
        return new Vector2(Mathf.Round((v.X - size.X) / 2), y);
    }

    private static string Facts(string text)
    {
        static string Esc(string t) => t.Replace("[", "[lb]");
        string muted = Ui.UiTheme.Muted.ToHtml(false);
        var lines = text.TrimEnd('\n').Split('\n').Select(line =>
        {
            if (line.Length == 0) return "[font_size=6] [/font_size]";
            return string.Join("\n", line.Split("   ", StringSplitOptions.RemoveEmptyEntries).Select(part =>
            {
                int colon = part.IndexOf(": ", StringComparison.Ordinal);
                return colon is > 0 and < 26
                    ? $"[color=#{muted}]{Esc(part[..colon])}[/color]  {Esc(part[(colon + 2)..].Trim())}"
                    : Esc(part.Trim());
            }));
        });
        return string.Join("\n", lines);
    }

    private static string PoliticsText(WorldSnapshot snap, int nation, int province)
    {
        if (snap.PoliticsWorld is not { } w || nation <= 0 || nation >= w.Government.Length || w.Government[nation] < 0) return "";
        var g = w.Governments[w.Government[nation]];
        double sep = w.Separatism[province - 1];
        return $"Government: {g.Name}, led by {w.Leader[nation]} ({w.Character[nation]}, approval {w.Approval[nation]:0}%, legitimacy {w.Legitimacy[nation]:0})\n" +
               (sep >= 1 ? $"Separatism: {sep:0}{(sep >= w.RebellionThreshold ? " — in rebellion" : "")}\n" : "");
    }

    private static string DiplomacyText(WorldSnapshot snap, int nation)
    {
        if (snap.DiplomacyWorld is not { } w || nation <= 0 || nation >= w.Relation.Length) return "";
        var blocs = w.Blocs.Where(b => b.Members.Contains(nation)).Select(b => b.Short).ToList();
        string rel = w.Relation[nation] switch { 1 => "our ally", 2 => "our rival", 3 => "rivals us", 4 => "guarantee", 5 => "same bloc", 6 => "non-aggression pact", _ => "" };
        string text = blocs.Count > 0 ? $"Blocs: {string.Join(", ", blocs)}\n" : "";
        if (snap.PlayerNation > 0 && nation != snap.PlayerNation)
            text += $"Opinion of us: {w.OpinionOfPlayer[nation]:+0;-0;0}{(rel.Length > 0 ? ", " + rel : "")} (H for diplomacy)\n";
        if (w.Unrecognized[nation]) text += "Not recognized by most nations\n";
        if (w.Sanctioned[nation]) text += "Under Council sanctions\n";
        return text;
    }

    private static string DepositText(WorldSnapshot snap, int id)
    {
        if (snap.Market is not { } m) return "";
        var lines = m.Deposits.Where(d => d.Province == id)
            .Select(d => $"  {m.Goods[d.Good].Name}: {d.Capacity:N1} of {d.Potential:N1} units/yr worked").ToList();
        return lines.Count == 0 ? "" : "\nDeposits:\n" + string.Join("\n", lines);
    }

    // ------------------------------------------------------------------ input & camera

    private Parallax2D _longitude = null!;
}
