using System.Runtime.CompilerServices;
using Meridian.Sim.Map;

namespace Meridian.Sim.Trade;

/// <summary>
/// Cheapest trade routes between every pair of nations (capital to capital) over land provinces and sea zones.
/// Land costs more per km than sea; closed chokepoints are impassable. Derived from the map, ownership and
/// closures, so it is not saved: <see cref="For"/> rebuilds it whenever any of those change.
/// </summary>
public sealed class TradeRoutes
{
    /// <summary>Route cost in km-equivalent; +infinity when there is no route. Index [from * n + to] with nation ids - 1.</summary>
    public double[] Cost { get; }
    /// <summary>Bit i set when the route passes chokepoint i (map order).</summary>
    public int[] ChokepointMask { get; }
    public int NationCount { get; }

    private readonly Graph _graph;
    private readonly int[] _origin;

    /// <summary>Kilometres of effort (infinite without a route). A nation born today has no routes until they are rebuilt tomorrow.</summary>
    public double CostBetween(int from, int to) => from > NationCount || to > NationCount ? double.PositiveInfinity : Cost[(from - 1) * NationCount + (to - 1)];
    public int MaskBetween(int from, int to) => from > NationCount || to > NationCount ? 0 : ChokepointMask[(from - 1) * NationCount + (to - 1)];

    private static readonly ConditionalWeakTable<Simulation, TradeRoutes> Cache = new();

    /// <summary>Routes for the simulation's current map, rebuilt when ownership or closures change.</summary>
    public static TradeRoutes For(Simulation sim)
    {
        // The fingerprint walks every province, so it is checked at most once per day of game time.
        int day = sim.State.Clock.Date.DayNumber;
        lock (Cache)
        {
            if (Cache.TryGetValue(sim, out var r) && r._checkedDay == day && r._closedCount == sim.State.Market.ClosedChokepoints.Count) return r;
            var key = RouteKey.Of(sim);
            if (r is null || !r._key.Equals(key))
            {
                r = new TradeRoutes(sim, key);
                Cache.AddOrUpdate(sim, r);
            }
            r._checkedDay = day;
            r._closedCount = sim.State.Market.ClosedChokepoints.Count;
            return r;
        }
    }

    /// <summary>Forces the next <see cref="For"/> to re-check the map (after ownership or closures change mid-day).</summary>
    public static void Invalidate(Simulation sim)
    {
        lock (Cache) if (Cache.TryGetValue(sim, out var r)) r._checkedDay = int.MinValue;
    }

    private int _checkedDay = int.MinValue;
    private int _closedCount = -1;

    /// <summary>
    /// Everything the routes depend on: the climate stage (Arctic routes), the closed chokepoints and each nation's trade origin.
    /// The sea and land graph itself does not depend on who owns a province, so ordinary cessions keep the routes.
    /// </summary>
    private sealed class RouteKey
    {
        public int Stage;
        public int[] Origins = Array.Empty<int>();
        public string[] Closed = Array.Empty<string>();

        public static RouteKey Of(Simulation sim)
        {
            var s = sim.State;
            var origins = new int[s.Nations.Count + 1];
            for (int i = 1; i < origins.Length; i++) origins[i] = Origin(sim, i);
            return new RouteKey { Stage = s.Climate.Stage, Origins = origins, Closed = s.Market.ClosedChokepoints.ToArray() };
        }

        public bool Equals(RouteKey o) => Stage == o.Stage && Origins.AsSpan().SequenceEqual(o.Origins)
            && Closed.Length == o.Closed.Length && Closed.Zip(o.Closed).All(x => string.Equals(x.First, x.Second, StringComparison.Ordinal));
    }

    private readonly RouteKey _key;

    /// <summary>Where a nation's trade starts: its capital if it still owns it, else its first province (0 if none).</summary>
    public static int Origin(Simulation sim, int nation)
    {
        var n = sim.State.Nation(nation);
        if (!n.Exists) return 0;
        if (n.Capital > 0 && sim.State.Province(n.Capital).Owner == nation) return n.Capital;
        foreach (var p in sim.State.Provinces)
            if (p.Owner == nation) return p.Id;
        return 0;
    }

    /// <summary>Preview only the initiator's routes with the extra closure, without changing any cached routes.</summary>
    public static bool RetainsAccess(Simulation sim,int nation,string channel)
    {
        int home=Origin(sim,nation);
        if(home==0 || channel.Length==0)return false;
        var s=sim.State;
        var graph=new Graph(sim.Map,TradeParams.For(sim.Content),s.Market.ClosedChokepoints.Append(channel).ToArray(),
            sim.Content.Defines.GetDouble("climate.arctic_latitude"),
            1-s.Climate.Stage*sim.Content.Defines.GetDouble("climate.arctic_discount"));
        int count=graph.NodeCount;
        var dist=new double[count];
        graph.Dijkstra(home-1,dist,new int[count],new int[count],new bool[count]);
        foreach(var n in s.Nations)
        {
            if(n.Id==nation || !n.Exists || Military.MilitaryModel.AtWar(s,nation,n.Id))continue;
            int destination=Origin(sim,n.Id);
            if(destination>0 && double.IsFinite(dist[destination-1]))return true;
        }
        return false;
    }

    private TradeRoutes(Simulation sim, RouteKey key)
    {
        _key = key;
        var map = sim.Map;
        var tp = TradeParams.For(sim.Content);
        _graph = new Graph(map, tp, sim.State.Market.ClosedChokepoints,
            sim.Content.Defines.GetDouble("climate.arctic_latitude"),
            1 - sim.State.Climate.Stage * sim.Content.Defines.GetDouble("climate.arctic_discount"));
        int n = sim.State.Nations.Count;
        NationCount = n;
        Cost = new double[n * n];
        ChokepointMask = new int[n * n];
        Array.Fill(Cost, double.PositiveInfinity);
        _origin = new int[n + 1];
        for (int i = 1; i <= n; i++) _origin[i] = Origin(sim, i);

        // Node of each nation's origin -> nations whose origin it is.
        var dist = new double[_graph.NodeCount];
        var prev = new int[_graph.NodeCount];
        var prevEdgeChoke = new int[_graph.NodeCount];
        var maskAt = new int[_graph.NodeCount];
        var done = new bool[_graph.NodeCount];
        for (int a = 1; a <= n; a++)
        {
            if (_origin[a] == 0) continue;
            _graph.Dijkstra(_origin[a] - 1, dist, prev, prevEdgeChoke, done);
            ComputeMasks(dist, prev, prevEdgeChoke, maskAt, done);
            for (int b = 1; b <= n; b++)
            {
                if (_origin[b] == 0) continue;
                int node = _origin[b] - 1;
                int k = (a - 1) * n + (b - 1);
                if (a == b) { Cost[k] = 0; continue; }
                Cost[k] = dist[node];
                ChokepointMask[k] = double.IsFinite(dist[node]) ? maskAt[node] : 0;
            }
        }
    }

    /// <summary>Chokepoints passed on the way to every node: a chokepoint zone entered from sea and left by sea, or a link crossed.</summary>
    private void ComputeMasks(double[] dist, int[] prev, int[] prevEdgeChoke, int[] maskAt, bool[] seen)
    {
        // Process nodes in order of distance so a node's predecessor is done first.
        var order = new int[dist.Length];
        for (int i = 0; i < order.Length; i++) order[i] = i;
        Array.Sort(dist.ToArray(), order);
        foreach (var v in order)
        {
            if (!double.IsFinite(dist[v])) break;
            int u = prev[v];
            if (u < 0) { maskAt[v] = 0; continue; }
            int m = maskAt[u];
            if (prevEdgeChoke[v] >= 0) m |= 1 << prevEdgeChoke[v];
            // u is a chokepoint zone passed through by sea (u's predecessor and v are both sea zones).
            if (_graph.IsSea(u) && _graph.IsSea(v) && prev[u] >= 0 && _graph.IsSea(prev[u]))
            {
                int c = _graph.ZoneChokepoint(u);
                if (c >= 0) m |= 1 << c;
            }
            maskAt[v] = m;
        }
    }

    /// <summary>The route between two nations as a list of (lon, lat) points, empty if there is none.</summary>
    public List<(double Lon, double Lat)> Path(int from, int to)
    {
        var result = new List<(double, double)>();
        if (from == to || _origin[from] == 0 || _origin[to] == 0) return result;
        var dist = new double[_graph.NodeCount];
        var prev = new int[_graph.NodeCount];
        var pc = new int[_graph.NodeCount];
        var done = new bool[_graph.NodeCount];
        _graph.Dijkstra(_origin[from] - 1, dist, prev, pc, done);
        int v = _origin[to] - 1;
        if (!double.IsFinite(dist[v])) return result;
        for (; v >= 0; v = prev[v]) result.Add(_graph.Position(v));
        result.Reverse();
        return result;
    }

    /// <summary>Routes from one nation to several others with a single search: target id -> (lon, lat) points (empty if none).</summary>
    public Dictionary<int, List<(double Lon, double Lat)>> PathsFrom(int from, IEnumerable<int> targets)
    {
        var result = new Dictionary<int, List<(double, double)>>();
        var list = targets.ToList();
        foreach (var t in list) result[t] = new List<(double, double)>();
        if (_origin[from] == 0) return result;
        var dist = new double[_graph.NodeCount];
        var prev = new int[_graph.NodeCount];
        var pc = new int[_graph.NodeCount];
        var done = new bool[_graph.NodeCount];
        _graph.Dijkstra(_origin[from] - 1, dist, prev, pc, done);
        foreach (var to in list)
        {
            if (to == from || to < 1 || to >= _origin.Length || _origin[to] == 0) continue;
            int v = _origin[to] - 1;
            if (!double.IsFinite(dist[v])) continue;
            var path = result[to];
            for (; v >= 0; v = prev[v]) path.Add(_graph.Position(v));
            path.Reverse();
        }
        return result;
    }

    public static double Km(double lon1, double lat1, double lon2, double lat2)
    {
        const double r = Math.PI / 180;
        double dlat = (lat2 - lat1) * r, dlon = (lon2 - lon1) * r;
        double a = Math.Sin(dlat / 2) * Math.Sin(dlat / 2) + Math.Cos(lat1 * r) * Math.Cos(lat2 * r) * Math.Sin(dlon / 2) * Math.Sin(dlon / 2);
        return 6371 * 2 * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>Provinces are nodes 0..P-1, sea zones P..P+S-1. Adjacency in CSR form.</summary>
    private sealed class Graph
    {
        public int NodeCount { get; }
        private readonly int _provinces;
        private readonly int[] _start, _to, _edgeChoke;
        private readonly double[] _w;
        private readonly int[] _zoneChoke;
        private readonly (double, double)[] _pos;

        public bool IsSea(int v) => v >= _provinces;
        public int ZoneChokepoint(int v) => _zoneChoke[v - _provinces];
        public (double Lon, double Lat) Position(int v) => _pos[v];

        public Graph(MapData map, TradeParams tp, IReadOnlyList<string> closed, double arcticLatitude, double arcticCost)
        {
            int p = map.Provinces.Count, s = map.SeaZones.Count;
            _provinces = p;
            NodeCount = p + s;
            _pos = new (double, double)[NodeCount];
            foreach (var d in map.Provinces) _pos[d.Id - 1] = (d.Lon, d.Lat);
            foreach (var z in map.SeaZones) _pos[p + z.Id - 1] = (z.Lon, z.Lat);

            var chokeIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < map.Chokepoints.Count; i++) chokeIndex[map.Chokepoints[i].Id] = i;
            _zoneChoke = new int[s];
            Array.Fill(_zoneChoke, -1);
            foreach (var z in map.SeaZones)
                if (z.Chokepoint is not null && chokeIndex.TryGetValue(z.Chokepoint, out var ci)) _zoneChoke[z.Id - 1] = ci;
            var closedZone = new bool[s];
            var closedSet = new HashSet<string>(closed, StringComparer.Ordinal);
            foreach (var c in map.Chokepoints)
                if (closedSet.Contains(c.Id))
                    foreach (var z in c.SeaZones) closedZone[z - 1] = true;
            // Links (e.g. canals) belong to their chokepoint.
            var linkChoke = new Dictionary<(int, int), int>();
            for (int i = 0; i < map.Chokepoints.Count; i++)
                foreach (var l in map.Chokepoints[i].Links)
                    if (l.Count == 2)
                    {
                        linkChoke[(l[0], l[1])] = i;
                        linkChoke[(l[1], l[0])] = i;
                    }

            var edges = new List<(int From, int To, double W, int Choke)>();
            void Both(int a, int b, double w, int c) { edges.Add((a, b, w, c)); edges.Add((b, a, w, c)); }
            double Dist(int a, int b) => Km(_pos[a].Item1, _pos[a].Item2, _pos[b].Item1, _pos[b].Item2);

            foreach (var d in map.Provinces)
            {
                int a = d.Id - 1;
                foreach (var nb in d.Neighbors)
                    if (nb > d.Id) Both(a, nb - 1, Dist(a, nb - 1) * tp.LandCostFactor, -1);
                foreach (var st in d.Straits)
                    if (st > d.Id) Both(a, st - 1, Dist(a, st - 1) * tp.StraitCostFactor, -1);
                foreach (var z in d.SeaNeighbors)
                    if (!closedZone[z - 1]) Both(a, p + z - 1, tp.PortCostKm + Dist(a, p + z - 1) * tp.SeaEntryFactor, -1);
            }
            foreach (var z in map.SeaZones)
            {
                if (closedZone[z.Id - 1]) continue;
                foreach (var nb in z.Neighbors)
                {
                    if (nb <= z.Id || closedZone[nb - 1]) continue;
                    int c = linkChoke.TryGetValue((z.Id, nb), out var lc) ? lc : -1;
                    if (c >= 0 && closedSet.Contains(map.Chokepoints[c].Id)) continue;
                    double factor = z.Lat >= arcticLatitude && map.SeaZone(nb).Lat >= arcticLatitude ? arcticCost : 1;
                    Both(p + z.Id - 1, p + nb - 1, Dist(p + z.Id - 1, p + nb - 1) * factor, c);
                }
            }
            edges.Sort((x, y) => x.From != y.From ? x.From.CompareTo(y.From) : x.To.CompareTo(y.To));
            _start = new int[NodeCount + 1];
            _to = new int[edges.Count];
            _w = new double[edges.Count];
            _edgeChoke = new int[edges.Count];
            for (int i = 0; i < edges.Count; i++)
            {
                _start[edges[i].From + 1]++;
                _to[i] = edges[i].To;
                _w[i] = edges[i].W;
                _edgeChoke[i] = edges[i].Choke;
            }
            for (int i = 0; i < NodeCount; i++) _start[i + 1] += _start[i];
        }

        public void Dijkstra(int source, double[] dist, int[] prev, int[] prevChoke, bool[] done)
        {
            Array.Fill(dist, double.PositiveInfinity);
            Array.Fill(prev, -1);
            Array.Fill(prevChoke, -1);
            Array.Clear(done);
            var heap = new PriorityQueue<int, (double, int)>();
            dist[source] = 0;
            heap.Enqueue(source, (0, source));
            while (heap.TryDequeue(out var u, out var key))
            {
                if (done[u]) continue;
                done[u] = true;
                for (int i = _start[u]; i < _start[u + 1]; i++)
                {
                    int v = _to[i];
                    double nd = key.Item1 + _w[i];
                    if (nd < dist[v] || (nd == dist[v] && !done[v] && u < prev[v]))
                    {
                        dist[v] = nd;
                        prev[v] = u;
                        prevChoke[v] = _edgeChoke[i];
                        heap.Enqueue(v, (nd, v));
                    }
                }
            }
        }
    }
}
