using Meridian.Sim.Commands;
using Meridian.Sim.Presentation;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Economy;

namespace Meridian.Sim;

public record PlayerOrder(string Action, int Revision, int Target = 0, double Rate = 0, ICommand? Command = null);
public record CampaignFrame(PlayerView Status, WorldSnapshot? World);
public record SeatView(int Id, string Name, bool Ready, bool Active);
public record OfferView(int Id, string From, string Kind);
public record PlayerView(int Nation, int Revision, string Date, bool Finished, double TaxRate,
    double Gdp, double Treasury, SeatView[] Seats, OfferView[] Offers, string? Error);

/// <summary>Owned by one host. Only the host resolves credentials to nation IDs.</summary>
public sealed class MultiplayerSession
{
    private readonly Simulation _sim;
    private readonly HashSet<int> _ready = [];
    private readonly object _gate = new();
    private int _revision;
    private readonly Dictionary<int, int> _minimumRevision = new();

    public MultiplayerSession(Simulation sim, params int[] nations)
    {
        var s = sim.State;
        if (s.PlayerNation != 0 || s.HumanNations.Length != 0 || s.PendingCommands.Count != 0)
            throw new InvalidOperationException("Start with an idle observer campaign.");
        var limit = sim.Content.Defines.GetInt("multiplayer_player_limit");
        if (nations.Length < 2 || nations.Length > limit || nations.Distinct().Count() != nations.Length ||
            nations.Any(id => id <= 0 || id > s.Nations.Count || !s.Nation(id).Exists))
            throw new ArgumentException($"Choose 2–{limit} distinct active nations.");
        _sim = sim;
        s.HumanNations = nations.ToArray();
    }

    public PlayerView Visit(int nation, PlayerOrder? order = null)
    {
        lock (_gate)
        {
            var s = _sim.State;
            if (!s.HumanNations.Contains(nation)) throw new UnauthorizedAccessException();
            string? error = order == null ? null : Submit(nation, order);
            var e = s.Nation(nation).Economy;
            return new(nation, _revision, s.Clock.Date.ToString(), s.Clock.IsFinished,
                e.TaxRate, e.Gdp, e.Treasury,
                s.HumanNations.Select(id => new SeatView(id, s.Nation(id).Name, _ready.Contains(id), s.Nation(id).Exists)).ToArray(),
                s.Diplomacy.Offers.Where(o => o.To == nation)
                    .Select(o => new OfferView(o.Id, s.Nation(o.From).Name, o.Kind)).ToArray(), error);
        }
    }

    private readonly Dictionary<int, SnapshotBuilder> _builders = new();

    public CampaignFrame Exchange(int nation, PlayerOrder order)
    {
        lock (_gate)
        {
            var status = Visit(nation, order.Action == "view" ? null : order);
            if (order.Revision == status.Revision) return new(status, null);
            if (!_builders.TryGetValue(nation, out var builder))
                _builders[nation] = builder = new SnapshotBuilder(_sim, nation);
            return new(status, builder.Build(true, 1));
        }
    }

    private string? Submit(int id, PlayerOrder order)
    {
        var s = _sim.State;
        if (order.Revision > _revision || order.Revision < _minimumRevision.GetValueOrDefault(id)) return "Campaign changed. Review and try again.";
        if (!s.Nation(id).Exists || s.Clock.IsFinished) return "Play has ended.";
        if (order.Action == "ready")
        {
            if (!_ready.Contains(id) && s.Cabinet.Offices.GetValueOrDefault(id) is { HoldReady: true, Pending: not null }) return "Resolve the pending cabinet decision before marking ready.";
            if (!_ready.Add(id)) _ready.Remove(id);
            if (s.HumanNations.All(n => !s.Nation(n).Exists || _ready.Contains(n)))
            {
                int month = s.Clock.Date.Month;
                while (!s.Clock.IsFinished && s.Clock.Date.Month == month) _sim.Step();
                _ready.Clear();
                foreach (int seat in s.HumanNations) _minimumRevision[seat] = _revision + 1;
            }
        }
        else
        {
            var e = s.Nation(id).Economy;
            ICommand? command = order.Action switch
            {
                "command" when order.Command is IPlayerCommand c && c.Nation == id => c,
                "tax" => new SetBudgetCommand { Nation = id, TaxRate = order.Rate, Military = e.Military,
                    Development = e.Development, Research = e.Research, Social = e.Social },
                "pact" when s.HumanNations.Contains(order.Target) && order.Target != id =>
                    new OfferTreatyCommand { Nation = id, Target = order.Target, Kind = "non_aggression" },
                "accept" or "decline" => new AnswerOfferCommand { Nation = id, Offer = order.Target, Accept = order.Action == "accept" },
                _ => null
            };
            if (command == null) return "Unsupported order or target.";
            if (command.Validate(_sim) is string reason) return reason;
            _sim.Enqueue(command);
            _sim.ApplyPendingCommands();
            _ready.Remove(id);
            if (command is OfferTreatyCommand treaty && s.IsHuman(treaty.Target))
            {
                _ready.Remove(treaty.Target);
                _minimumRevision[treaty.Target] = _revision + 1;
            }
        }
        _minimumRevision[id] = ++_revision;
        return null;
    }
}
