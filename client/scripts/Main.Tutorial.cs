using System.Collections.Generic;
using Godot;
using Meridian.Client.Ui;

namespace Meridian.Client;

/// <summary>
/// The guided first year: three tasks the simulation picks for the player's nation, then a first ambition. It is offered on first launch
/// (saved as tutorial_done in the preferences), can be reopened from the Game menu, and --tutorial forces it for previews.
/// </summary>
public partial class Main
{
    private Tutorial? _tutorial;
    private bool _tutorialForced;
    private int _tutorialStep;

    private bool TutorialDone => _prefs.HasSectionKey("game", "tutorial_done") && (int)_prefs.GetValue("game", "tutorial_done") == 1;

    private void MaybeStartTutorial(CanvasLayer layer)
    {
        if (_tutorialForced || !TutorialDone && !_checkCampaign && _screenshotPath is null && _link == null) StartTutorial(layer);
    }

    private void StartTutorial(Node layer)
    {
        if (_tutorial is not null && IsInstanceValid(_tutorial)) return;
        int guided = _snap?.PlayerNation ?? 0;
        if (guided > 0 && _snap!.FirstYear.Length == 0) Issue(new Meridian.Sim.Ideas.FirstYearCommand { Nation = guided });
        // Three tasks chosen by the simulation for this nation; their order and text can change as the world does.
        Meridian.Sim.Ideas.GuideTask? Task(int i) => _snap is { } now && i < now.FirstYear.Length ? now.FirstYear[i] : null;
        TutorialStep Step(int i) => new("Your first year", "Choose a nation first.", () => Task(i)?.Done == true, () => Task(i) switch
        {
            { Id: "shortage" } when !_trade.Visible => FindButton(this, "Trade"),
            { Id: "treaty" } when !_diplomacy.Visible => FindButton(this, "Diplomacy"),
            { Id: "test" } t when !_military.Visible && !_diplomacy.Visible => FindButton(this, t.Text.Contains("(G)") ? "Army" : "Diplomacy"),
            _ => null,
        }, () => Task(i) is { } t ? (t.Title, t.Text) : ("Your first year", "Your tasks appear here as soon as you lead a nation. If the guide has run out, reopen it from the Game menu."));
        _tutorial = new Tutorial(new List<TutorialStep>
        {
            new("Choose a nation", "Click any province on the map, then press Play as in the province panel.",
                () => _snap?.PlayerNation > 0, () => _playAs),
            new("Your first year", "Three tasks teach the essentials: fix a shortage, sign a treaty and pass a test of strength. " +
                "They stay in the National watch list, so you can hide this card at any time. Start the clock with Space; + and − change speed.",
                () => !_runner.Paused),
            Step(0), Step(1), Step(2),
            new("Name your next goal", "An ambition gives the next 10 to 20 years a purpose and a permanent reward. Open Politics (I), Ambitions, and choose one.",
                () => _snap?.PlayerAmbitions?.Current is not null, () => FindButton(this, "Politics")),
            new("Over to you", "Watch your ambition at the top of the National watch list. When a department becomes a chore, hand it to a minister: World (F2), Cabinet. " +
                "F10 saves the game. Every number has a tooltip."),
        }, _tutorialStep);
        _tutorialStep = 0;
        _tutorial.Placement = TutorialPlace;
        _tutorial.Finished += () =>
        {
            _tutorial = null;
            _prefs.SetValue("game", "tutorial_done", 1);
            if (!_checkCampaign) _prefs.Save(Preferences);
        };
        layer.AddChild(_tutorial);
    }

    private static Button? FindButton(Node root, string text)
    {
        foreach (var child in root.GetChildren())
        {
            if (child is Button b && b.Text == text && b.IsVisibleInTree()) return b;
            if (FindButton(child, text) is { } found) return found;
        }
        return null;
    }
}
