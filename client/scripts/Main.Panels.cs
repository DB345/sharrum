using Meridian.Client.Ui;
using System;
using System.Linq;
using Godot;
using Meridian.Sim.Presentation;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Economy;
using Meridian.Sim.EnvironmentModel;
using static Meridian.Sim.Economy.EconomyPresentation;

namespace Meridian.Client;

public partial class Main
{
    private AcceptDialog _overview = null!;
    private Label _overviewText = null!, _overviewDeterrence = null!;
    private DeterrenceBadge _overviewBadge = null!;
    private int _overviewId, _founder;
    private Button _formation = null!;
    private ConfirmationDialog _found = null!;
    private string _formationId = "";
    private AcceptDialog _proposal = null!;
    private int _offer, _recipient;
    private AcceptDialog _briefing = null!;
    private Alert? _decision;
    private Button _yes = null!, _no = null!;

    private void Briefing(Alert alert)
    {
        _decision = alert;
        _recipient = _snap!.PlayerNation;
        _briefing.Title = alert.Title;
        bool crisis = alert.Key.StartsWith("crisis:");
        bool investment = alert.Key == "econ_fund_idle";
        _yes.Text = crisis ? "Fund relief" : investment ? "Auto-invest" : "Review politics";
        _no.Text = crisis ? "Stop relief" : investment ? "Reserve funds" : "View nation";
        _briefing.DialogText = CampaignReport.Narrative(_content, crisis ? "crisis" : alert.Key, alert.Description);
        if (crisis && _snap.Crises is { } c)
            _briefing.DialogText += $"\n\nAll emergencies · {EconomyPresentation.Money(c.MonthlyCost)} each per month · {c.Reduction:P0} reduction. Relief is {(c.Relief ? "on" : "off")}.";
        _briefing.PopupCentered();
    }

    private void Respond(bool yes)
    {
        _briefing.Hide();
        if (_decision is not { } a || _snap == null || _recipient != _snap.PlayerNation ||
            !_snap.Alerts.Any(current => current.Key == a.Key)) return;
        if (a.Key.StartsWith("crisis:"))
            Issue(new ReliefCommand { Nation = _recipient, Enabled = yes });
        else if (a.Key == "econ_fund_idle")
            Issue(new SetAutoInvestCommand { Nation = _recipient, Enabled = yes });
        else if (yes)
        {
            if (!_politics.Visible) TogglePolitics();
            _politics.MoveToFront();
            _politics.ShowTab(4);
        }
        else ShowNation(a.TargetNation);
    }

    private void BuildProposal(CanvasLayer layer)
    {
        _briefing = new AcceptDialog { OkButtonText = "Close", DialogAutowrap = true, MinSize = new(540,290) };
        layer.AddChild(_briefing);
        _yes = _briefing.AddButton("Review", false, "yes");
        _no = _briefing.AddButton("View nation", true, "no");
        _briefing.CustomAction += action => Respond(action == "yes");
        _proposal = new AcceptDialog { OkButtonText = "Later", MinSize = new(490, 245), DialogAutowrap = true };
        layer.AddChild(_proposal);
        _proposal.AddButton("Accept", false, "accept");
        _proposal.AddButton("Decline", true, "decline");
        _proposal.CustomAction += action =>
        {
            _proposal.Hide();
            if (OfferAvailable(_snap!))
                Issue(new AnswerOfferCommand { Nation = _recipient, Offer = _offer, Accept = action == "accept" });
        };
    }

    private bool OfferAvailable(WorldSnapshot snapshot) =>
        snapshot.PlayerDiplomacy is { } p && p.Nation == _recipient && p.Offers.Any(o => o.Id == _offer);

    private bool ShowProposal(Alert alert)
    {
        if (!alert.Key.StartsWith("offer_", StringComparison.Ordinal) ||
            !int.TryParse(alert.Key.AsSpan(6), out _offer) || _snap?.PlayerDiplomacy is not { } p ||
            p.Offers.FirstOrDefault(o => o.Id == _offer) is not { } offer) return false;
        _recipient = p.Nation;
        _proposal.Title = $"Message from {offer.FromName}";
        _proposal.DialogText = CampaignReport.Narrative(_content, "offer", offer.Text) + $"\n\nReply by {offer.Expires}. Choose Later to keep this in Diplomacy → Offers.";
        _proposal.PopupCentered();
        return true;
    }

    private void BuildOverview(CanvasLayer layer, VBoxContainer province)
    {
        _overview = new AcceptDialog { Title = "Nation overview", OkButtonText = "Close", MinSize = new(510, 340) };
        layer.AddChild(_overview);
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 8);
        var standing = new HBoxContainer();
        standing.AddThemeConstantOverride("separation", 8);
        _overviewBadge = new DeterrenceBadge();
        _overviewDeterrence = new Label { VerticalAlignment = VerticalAlignment.Center };
        Tooltips.Attach(_overviewDeterrence, () =>
            $"{DeterrenceIcons.Title(_overviewBadge.Mark)}\n{DeterrenceIcons.Explain(_overviewBadge.Mark)}");
        standing.AddChild(_overviewBadge);
        standing.AddChild(_overviewDeterrence);
        _overviewText = new Label();
        body.AddChild(standing);
        body.AddChild(_overviewText);
        _overview.AddChild(body);
        _overview.AddButton("Capital", false, "capital");
        _overview.AddButton("Diplomacy", true, "relations");
        _formation = _overview.AddButton("Formation", true, "formation");
        _found = new ConfirmationDialog { MinSize = new(560, 300) };
        layer.AddChild(_found);
        _found.Confirmed += () =>
        {
            if (_snap?.PlayerNation == _founder && _snap.Formation is { Ready: true } current &&
                current.Id == _formationId)
                Issue(new Sim.Politics.FormNationCommand { Nation = _founder, Formation = current.Id });
        };
        _overview.CustomAction += action =>
        {
            _overview.Hide();
            if (action == "formation")
            {
                if (_snap?.Formation is not { } f || _overviewId != _snap.PlayerNation) return;
                _founder = _overviewId;
                _formationId = f.Id;
                _found.Title = $"Form {f.Name}";
                _found.OkButtonText = $"Form {f.Name}";
                UpdateFormation(_snap);
                _found.PopupCentered();
                return;
            }
            if (action == "capital") FocusProvince(_snap!.Nation(_overviewId).Capital);
            else
            {
                _diplomacy.Focus(_overviewId);
                _diplomacy.Show();
                _diplomacy.Update(_snap!);
            }
        };
        var button = new Button { Text = "Nation overview", FocusMode = Control.FocusModeEnum.None };
        button.Pressed += () => ShowNation(_snap!.ProvinceOwner[_selected - 1]);
        province.AddChild(button);
        _topBar.NationClicked += () => ShowNation(_snap!.PlayerNation);
    }

    private void UpdateFormation(WorldSnapshot snap)
    {
        if (snap.PlayerNation != _founder || snap.Formation is not { } f || f.Id != _formationId)
        {
            _found.Hide();
            return;
        }
        _found.DialogText = f.Requirements + "\n\n" + (f.Ready
            ? "Permanently change your name, flag and colour. Keep your government and territory."
            : "Acquire the missing territories to unlock this decision.");
        _found.GetOkButton().Disabled = !f.Ready || snap.Finished;
    }

    private void ShowNation(int id)
    {
        if (id <= 0 || _snap == null) return;
        _overviewId = id;
        RefreshNation(_snap);
        _overview.PopupCentered();
    }

    private void RefreshNation(WorldSnapshot snap)
    {
        var r = snap.Ledger.FirstOrDefault(x => x.Nation == _overviewId);
        if (r == null) { _overview.Hide(); return; }
        _overview.Title = r.Name;
        _formation.Visible = snap.PlayerNation == _overviewId && snap.Formation != null;
        string leadership = "";
        if (snap.PoliticsWorld is { } w && w.Government[r.Nation] >= 0)
            leadership = $"{w.Governments[w.Government[r.Nation]].Name}   ·   {w.Leader[r.Nation]}, {w.Character[r.Nation]}\n" +
                $"Approval {w.Approval[r.Nation]:N0}%    Legitimacy {w.Legitimacy[r.Nation]:N0}\n\n";
        _overviewText.Text = $"{r.Continent}    ·    Capital {r.Capital}    ·    {r.Provinces} provinces\n\n" +
            leadership + $"Population {People(r.Population)}    ·    GDP {Money(r.Gdp)}\n" +
            $"GDP per person ${r.GdpPerCapita:N0}    ·    {r.TierName}\n" +
            $"Credit rating {r.Rating}    ·    Stability {r.Stability:+0.00;-0.00;0.00}\n" +
            $"{r.EraName}    ·    {r.Techs} technologies\n\n" + DiplomacyText(snap, r.Nation);
        var srow = snap.Strategic?.Rows.FirstOrDefault(x => x.Nation == r.Nation);
        var mark = DeterrenceIcons.Of(srow);
        string detail = srow is null ? "" : $"Missile defense {srow.Defense} · {srow.Status}" +
            (srow.Project != "—" ? $" · Project {srow.Project}" : "");
        _overviewBadge.Set(mark, detail);
        _overviewDeterrence.Text = DeterrenceIcons.Title(mark) + (detail.Length > 0 ? $"   ·   {detail}" : "");
    }

    private void OpenAlert(Alert alert)
    {
        if (ShowProposal(alert)) return;
        if (alert.Key.StartsWith("event_") || alert.Key.StartsWith("crisis:") || alert.Key == "econ_fund_idle")
        {
            Briefing(alert);
            return;
        }
        var key = alert.Key.Split('_', ':', '.')[0];
        void Open(Control panel, Action toggle)
        {
            if (!panel.Visible) toggle();
            panel.MoveToFront();
        }
        switch (key)
        {
            case "plants": OpenDesk("Factories"); break;
            case "corp": Open(_corporations, ToggleCorporations); break;
            case "econ": Open(_budget, ToggleBudget); break;
            case "trade": case "factory": Open(_trade, ToggleTrade); break;
            case "tech": case "research": case "project": case "era": Open(_tech, ToggleTech); break;
            case "crisis": case "power":
                Open(_energy, ToggleEnergy);
                _energy.ShowTab(key == "crisis" ? EnergyPanel.ClimateTab : 0);
                break;
            case "demand": case "protest": case "election": case "coup": case "revolution":
            case "separatism": case "agenda": case "event": case "transitional":
                Open(_politics, TogglePolitics);
                _politics.ShowTab(key switch { "election" => 2, "demand" or "protest" => 1, "event" => 4, _ => 0 });
                break;
            case "ideas": case "ambition": case "focus": case "drive":
                Open(_politics, TogglePolitics);
                _politics.ShowTab(key is "focus" or "drive" ? Ui.PoliticsPanel.FocusTab : key == "ambition" ? Ui.PoliticsPanel.AmbitionsTab : alert.Key.StartsWith("ideas_path") ? 6 : 5);
                break;
            case "movement": case "gap": case "loose": case "offer": case "resolution": case "council":
            case "sanctioned": case "unrecognized": case "bloc": case "dip":
                Open(_diplomacy, ToggleDiplomacy);
                _diplomacy.ShowTab(key switch { "offer" => 2, "bloc" => 3, "resolution" or "council" => 4,
                    "movement" => 6, "gap" or "loose" => 7, _ => 5 });
                break;
            case "peace": case "war": case "conflict": case "sanctions": case "coalition": case "insurgency":
            case "supply": case "underfunded": case "blockade": case "bombed": case "air": case "navy": case "mil":
                Open(_military, ToggleMilitary);
                _military.ShowTab(key switch { "sanctions" or "coalition" => 8, "air" or "bombed" => 7,
                    "navy" or "blockade" => 6, "supply" or "underfunded" => 0, _ => 3 });
                break;
            default:
                if (alert.TargetProvince > 0) FocusProvince(alert.TargetProvince);
                else ShowNation(alert.TargetNation);
                break;
        }
    }
}
