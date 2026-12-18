using System.Collections.Generic;
using Godot;
using Meridian.Client.Ui;

namespace Meridian.Client;

/// <summary>
/// The first-run tour: picking a nation, time, the map, map modes, the main panels and the Game menu. It starts on first launch
/// (saved as tutorial_done in the preferences), can be replayed from the Game menu, and --tutorial forces it for previews.
/// </summary>
public partial class Main
{
    private Tutorial? _tutorial;
    private bool _tutorialForced;
    private int _tutorialStep;

    private void MaybeStartTutorial(CanvasLayer layer)
    {
        bool done = _prefs.HasSectionKey("game", "tutorial_done") && (int)_prefs.GetValue("game", "tutorial_done") == 1;
        if (_tutorialForced || !done && !_checkCampaign && _screenshotPath is null && _link == null) StartTutorial(layer);
    }

    private void StartTutorial(Node layer)
    {
        if (_tutorial is not null && IsInstanceValid(_tutorial)) return;
        var startMode = _map.Mode;
        _tutorial = new Tutorial(new List<TutorialStep>
        {
            new("Welcome to Meridian", "You lead a nation through the 21st century, from January 1999. This short tour shows the essentials. " +
                "Every number and button has a tooltip: hover it for the details."),
            new("Choose a nation", "Click any province on the map, then press Play as in the province panel. You can switch later, or observe.",
                () => _snap?.PlayerNation > 0, () => _playAs),
            new("Time", "The world runs in real time. Space pauses and resumes; + and − change speed. Start the clock now.",
                () => !_runner.Paused),
            new("Moving around", "Pan with WASD, the arrow keys or by dragging. Zoom with the mouse wheel. Zoom in past 5× to see units as models, " +
                "with ports, airfields and landmarks.", () => _map.Zoom >= 2.5f),
            new("Map modes", "Each key switches what the map shows: E terrain, Y economy, Z diplomacy, . supply, \\ intelligence, ' deterrence and more. " +
                "Try one, or click a button bottom right.", () => _map.Mode != startMode, () => _modeButtons.TryGetValue(MapMode.Terrain, out var b) ? (Control)b.GetParent() : null),
            new("The budget", "F opens the budget: taxes, spending and debt drive everything else.", () => _budget.Visible, () => FindButton(this, "Budget")),
            new("Armies and wars", "G opens armies and wars. Select an army, then right-click a province to march. Its supply line, " +
                "veterancy and war damage at home are shown here.", () => _military.Visible, () => FindButton(this, "Army")),
            new("Diplomacy and spies", "H opens diplomacy: treaties, blocs and intelligence orders against any nation. The \\ map shows your spy networks.",
                () => _diplomacy.Visible || _map.Mode == MapMode.Intelligence, () => FindButton(this, "Diplomacy")),
            new("Saving and settings", "F10 opens the Game menu: save and load, autosave, graphics settings for slower PCs, and this tour again.",
                () => _menu.Visible, () => FindButton(this, "Game  F10")),
            new("Over to you", "Open World with F2 to manage supply shocks, army groups, construction and promises. F4 opens the cabinet. Change automatic pauses in its Settings tab."),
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
