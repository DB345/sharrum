using System;
using System.Linq;
using Godot;
using Meridian.Sim;
using Meridian.Sim.Commands;

namespace Meridian.Client;

public partial class Main
{
    private CampaignLink? _link;
    private ConfirmationDialog _join = null!;
    private LineEdit _host = null!, _code = null!;
    private Button _network = null!;
    private Label _connection = null!;
    private const string Shortcuts = "Drag  Pan    Wheel  Zoom    Space  Pause / Ready    F4  Cabinet    L  Ledger    F  Budget    H  Diplomacy";
    private string _hash = "";
    private PlayerView? _lastStatus;

    private void BuildNetwork(CanvasLayer layer)
    {
        _network = new Button { Text = "Join game  F9", FocusMode = Control.FocusModeEnum.None };
        _footer.AddChild(_network);
        var world=new Button{Text="World  F2",FocusMode=Control.FocusModeEnum.None,TooltipText="Supply crises, forces, government, regional development, talks and national goals."};
        world.Pressed+=()=>WorldPage("Supply");
        _footer.AddChild(world);
        _worldButton=world;
        _join = new ConfirmationDialog { Title = "Private campaign", OkButtonText = "Join", MinSize = new(410, 205) };
        layer.AddChild(_join);
        var box = new VBoxContainer();
        _join.AddChild(box);
        box.AddChild(new Label { Text = "Host address · trusted LAN only" });
        _host = new LineEdit { Text = "http://127.0.0.1:5080" };
        box.AddChild(_host);
        _code = new LineEdit { PlaceholderText = "Private seat code", Secret = true };
        box.AddChild(_code);
        _connection = Ui.UiTheme.Caption(new Label { Text = Shortcuts, MouseFilter = Control.MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center });
        _footer.AddChild(_connection);
        _network.Pressed += NetworkMenu;
        _join.Confirmed += ConnectCampaign;
        _join.Canceled += () => _code.Clear();
        if (!_checkCampaign && OS.HasEnvironment("MERIDIAN_SEAT"))
        {
            _code.Text = OS.GetEnvironment("MERIDIAN_SEAT");
            if (OS.HasEnvironment("MERIDIAN_HOST")) _host.Text = OS.GetEnvironment("MERIDIAN_HOST");
            ConnectCampaign();
        }
    }

    private void NetworkMenu()
    {
        if (_busy) return;
        if (_link == null) { _join.PopupCentered(); return; }
        _link.Dispose();
        _link = null;
        _lastStatus = null;
        _summaryShown = false;
        _connection.Text = Shortcuts;
        _network.Text = "Join game  F9";
        _playAs.Show();
        _topBar.Network(null);
        ApplySnapshot(_runner.Snapshot, true);
    }

    private void ConnectCampaign()
    {
        var code = _code.Text.Trim();
        _code.Clear();
        if (!Uri.TryCreate(_host.Text.Trim(), UriKind.Absolute, out var host) ||
            host.Scheme is not ("http" or "https") || code.Length != 32 || !code.All(Uri.IsHexDigit))
        {
            _connection.Text = "Enter a host URL and 32-digit seat code.";
            return;
        }
        _runner.Paused = true;
        _summaryShown = false;
        _ai.Hide();
        _link = new CampaignLink(host, code.ToUpperInvariant(), _hash);
        _network.Text = "Cancel join";
        _playAs.Hide();
        _connection.Text = "Joining…";
    }

    private void PumpCampaign(double delta)
    {
        if (_link == null) { ApplySnapshot(_runner.Snapshot); return; }
        _link.Pump(delta);
        _connection.Text = _link.Message ?? (_link.World == null ? "Joining…" : Shortcuts);
        if (_link.World == null) return;
        ApplySnapshot(_link.World);
        if (_lastStatus?.Revision == _link.Status!.Revision) return;
        if (_lastStatus == null) _sound.Play(Ui.Sfx.Join);
        _lastStatus = _link.Status;
        _network.Text = "Leave game";
        _topBar.Network(_lastStatus);
        GD.Print($"Campaign seat {_lastStatus.Nation} · {_lastStatus.Date} · revision {_lastStatus.Revision}");
    }

    private void Issue(ICommand command)
    {
        if (_snap?.Finished == true) return;
        _moveKey = default;
        if (_link == null) _runner.Enqueue(command);
        else _link.Send(command);
    }

    private void ToggleClock()
    {
        if (_snap?.Finished == true) return;
        if (_link == null) _runner.Paused = !_runner.Paused;
        else _link.Send(null);
    }
}
