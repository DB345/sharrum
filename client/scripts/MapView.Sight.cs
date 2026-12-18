using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Godot;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

public partial class MapView
{
    // Filter before clustering, picking, drawing and sound detection. Public borders stay known.
    internal MilitaryWorldSnapshot? Contacts { get; private set; }
    private readonly MeshInstance2D _mist = new();
    private HashSet<int> _landSight = new(), _seaSight = new();
    public bool InSight(int id) => _snap.PlayerNation == 0 || _landSight.Contains(id);

    private void Survey()
    {
        int me = _snap.PlayerNation;
        var world = _snap.MilitaryWorld;
        Contacts = world;
        _mist.Visible = me != 0 && Mode is MapMode.Political or MapMode.Terrain;
        if (me == 0) return;
        var land = new HashSet<int>();
        var sea = new HashSet<int>();
        var watched = new HashSet<int>();
        void Watch(int id)
        {
            if (id <= 0 || id > _mapData.Provinces.Count || !watched.Add(id)) return;
            land.Add(id);
            var p = _mapData.Province(id);
            land.UnionWith(p.Neighbors);
            sea.UnionWith(p.SeaNeighbors);
        }
        var allies = _snap.PlayerDiplomacy?.Nations.Where(n => n.Allied).Select(n => n.Id).ToHashSet();
        foreach (var p in _mapData.Provinces)
        {
            int holder = HolderOf(p.Id);
            if (holder == me) Watch(p.Id);
            else if (allies?.Contains(holder) == true) land.Add(p.Id);
        }
        if (world != null)
        {
            foreach (var a in world.Armies)
                if (a.Owner == me && a.Units > 0) Watch(a.Location);
            if (!world.AirWings.IsDefault)
                foreach (var w in world.AirWings)
                    if (w.Owner == me && w.Size > 0) Watch(w.Location);
            if (!world.Fleets.IsDefault)
                foreach (var f in world.Fleets)
                    if (f.Owner == me && f.Ships > 0 && f.Zone > 0)
                    {
                        var zone = _mapData.SeaZone(f.Zone);
                        sea.Add(f.Zone);
                        sea.UnionWith(zone.Neighbors);
                        land.UnionWith(zone.CoastalProvinces);
                    }
            Contacts = world with
            {
                Armies = world.Armies.Where(a => a.Owner == me || land.Contains(a.Location))
                    .Select(a => a.Owner != me && !land.Contains(a.Next) ? a with { Next = 0, Progress = 0 } : a).ToImmutableArray(),
                Fleets = world.Fleets.IsDefault ? default : world.Fleets.Where(f => f.Owner == me || sea.Contains(f.Zone))
                    .Select(f => f.Owner != me && !sea.Contains(f.Next) ? f with { Next = 0, Progress = 0 } : f).ToImmutableArray(),
                AirWings = world.AirWings.IsDefault ? default : world.AirWings.Where(w => w.Owner == me || land.Contains(w.Location)).ToImmutableArray(),
                RecentBattles = world.RecentBattles.IsDefault ? default : world.RecentBattles.Where(b => b.Winner == me || b.Loser == me).ToImmutableArray(),
                Battles = world.Battles.Where(b => land.Contains(b.Province)).ToImmutableArray(),
                Bombed = world.Bombed.IsDefault ? default : world.Bombed.Where(b => land.Contains(b.Province)).ToImmutableArray(),
                Blockaded = world.Blockaded.IsDefault ? default : world.Blockaded.Where(land.Contains).ToImmutableArray()
            };
        }
        if (_mist.Mesh != null && land.SetEquals(_landSight) && sea.SetEquals(_seaSight)) return;
        _landSight = land;
        _seaSight = sea;
        SetMesh(_mist, _geo.Provinces.Where(p => !land.Contains(p.Id))
            .Concat(_geo.SeaZones.Where(z => !sea.Contains(z.Id))), _ => new Color("101e364f"));
    }
}
