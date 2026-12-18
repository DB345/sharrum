using Meridian.Sim.Commands;
using Meridian.Sim.Military;
using Meridian.Sim.Presentation;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Economy;

namespace Meridian.Sim;

public record PlayerOrder(string Action, int Revision, int Target = 0, double Rate = 0, ICommand? Command = null);
public record CampaignFrame(PlayerView Status, WorldSnapshot? World, MovementPreview? Preview = null);

/// <summary>Read-only movement feedback shared by the host and local runner. Only a visible enemy can supply a forecast.</summary>
public record MovementPreview(string? Blocked, string? Forecast = null)
{
    public static MovementPreview Read(Simulation sim, int seat, ICommand? command)
    {
        if (command is not IPlayerCommand owner || owner.Nation != seat) return new("Wrong seat.");
        if (command is MoveFleetCommand fleet) return new(fleet.Validate(sim));
        if (command is not MoveArmyCommand move) return new("Select an army or a fleet.");
        var reason = move.Validate(sim);
        int tile = move.Province;
        if (reason != null || !Observed(sim, seat, tile)) return new(reason);
        return new(null, Combat.Forecast(sim, seat, move.Army, tile));
    }

    // Mirror the land contacts in MapView.Survey. An ally shares only the ground it holds.
    private static bool Observed(Simulation sim, int seat, int tile)
    {
        var state = sim.State;
        if (tile <= 0 || tile > state.Provinces.Count) return false;
        int Holder(int p) => state.Province(p).Controller is > 0 and var id ? id : state.Province(p).Owner;
        int holder = Holder(tile);
        if (holder == seat || holder > 0 && DiplomacyModel.Allied(state, holder, seat)) return true;
        var province = sim.Map.Province(tile);
        if (province.Neighbors.Any(n => Holder(n) == seat)) return true;
        bool Nearby(int p) => p == tile || province.Neighbors.Contains(p);
        var forces = state.Military;
        return forces.Armies.Any(a => a.Owner == seat && a.Units.Count > 0 && Nearby(a.Location))
            || forces.AirWings.Any(w => w.Owner == seat && w.Size > 0 && Nearby(w.Location))
            || forces.Fleets.Any(f => f.Owner == seat && f.Ships.Count > 0 && province.SeaNeighbors.Contains(f.Location));
    }
}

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

    private MultiplayerSession(Simulation sim) => _sim=sim;

    // A checkpoint never serializes the lobby, access codes, ready votes or transport revisions.
    public static MultiplayerSession Restore(Simulation sim,int[] seats)
    {
        var s=sim.State;
        if(s.PlayerNation!=0 || s.PendingCommands.Count!=0 || seats.Length<2 ||
           !s.HumanNations.SequenceEqual(seats) || seats.Distinct().Count()!=seats.Length ||
           seats.Any(id=>id<=0 || id>s.Nations.Count))
            throw new ArgumentException("This slot belongs to a different campaign. Use the original seats in the same order.");
        return new MultiplayerSession(sim);
    }
    public void Checkpoint(string path)
    {
        lock(_gate) _sim.Save(path);
    }
    public Action<string>? CheckpointWarning {get;set;}
    public string? SavePath {get;set;}

    public PlayerView Visit(int nation, PlayerOrder? order = null)
    {
        lock (_gate)
        {
            var s = _sim.State;
            if (!s.HumanNations.Contains(nation)) throw new UnauthorizedAccessException();
            string? error = order == null ? null : Submit(nation, order);
            if(SavePath!=null && order!=null && error==null)
            {
                try { Checkpoint(SavePath); }
                catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
                { CheckpointWarning?.Invoke("Campaign not saved. "+ex.Message); }
            }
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
            var status = Visit(nation, order.Action is "view" or "preview" ? null : order);
            if (order.Action == "preview" && order.Revision == status.Revision)
                return new(status, null, MovementPreview.Read(_sim, nation, order.Command));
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
                int serial=s.Affairs.Serial, first=s.Military.NextBattle;
                var holds=s.HumanNations.Where(x=>s.Nation(x).Exists && s.Affairs.Governments.GetValueOrDefault(x)?.HoldTurn==true).ToArray();
                int days=0;
                while (!s.Clock.IsFinished && s.Clock.Date.Month == month)
                {
                    _sim.Step();days++;
                    if(holds.Length==0)continue;
                    if(serial!=s.Affairs.Serial || holds.Any(n=>Affairs.Governance.Contact(s,n,first)) ||
                        days>=Affairs.PolicyBook.For(_sim).PauseDays && holds.Any(n=>MilitaryModel.AtWar(s,n)))break;
                }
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
            if(command is Affairs.Negotiate deal && s.IsHuman(deal.Other))
            {
                _ready.Remove(deal.Other);
                _minimumRevision[deal.Other]=_revision+1;
            }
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
