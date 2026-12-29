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

/// <summary>Trade routes, and the outline of the selection.</summary>
public partial class MapView
{
    /// <summary>Shows (or with null hides) the player's trade routes to their partners.</summary>
    public void ShowRoutes(PlayerTrade? trade)
    {
        if (ReferenceEquals(_routes.Trade, trade)) return;
        _routes.Trade = trade;
        _routes.QueueRedraw();
    }

    /// <summary>Trade routes from the player's capital to each partner (yellow; red for rivals), width by trade value.</summary>
    private partial class RouteLayer(MapView map) : Node2D
    {
        public PlayerTrade? Trade;
        private ulong _pulse;
        public override void _Process(double delta)
        {
            if (Trade == null || map.DetailLevel < 2) return;
            ulong frame = Time.GetTicksMsec()/66ul;
            if (frame != _pulse) QueueRedraw();
            _pulse = frame;
        }

        public override void _Draw()
        {
            if (Trade is null || Trade.Partners.Length == 0) return;
            double top = Trade.Partners.Max(p => p.Exports + p.Imports);
            float w = map.DefFloat("client.route_px") / map.Zoom;
            foreach (var p in Trade.Partners)
            {
                if (p.Route.Length < 2) continue;
                var c = map.DefColor(p.Rival ? "client.route_rival_color" : "client.route_color");
                float width = w * (0.5f + 1.5f * (float)((p.Exports + p.Imports) / System.Math.Max(top, 1e-9)));
                var segs = new List<Vector2>();
                var prev = map._geo.Project(p.Route[0].Lon, p.Route[0].Lat);
                for (int i = 1; i < p.Route.Length; i++)
                {
                    var next = map._geo.Project(p.Route[i].Lon, p.Route[i].Lat);
                    segs.Add(prev); segs.Add(map.Near(prev,next));
                    prev = next;
                }
                if (segs.Count > 0) DrawMultiline(segs.ToArray(), c, width);
                // Keep the pulse speed continuous through ports and across the date line.
                if (map.DetailLevel < 2 || p.Exports + p.Imports <= 0 || !double.IsFinite(p.RouteKm)) continue;
                float length = 0;
                for (int j=0;j<segs.Count;j+=2) length += segs[j].DistanceTo(segs[j+1]);
                if (length * map.Zoom < 35) continue;
                int pulses=1+(int)(2*(p.Exports+p.Imports)/System.Math.Max(top,1e-9));
                float step=length/pulses;
                float offset=Mathf.PosMod(Time.GetTicksMsec()*0.015f+p.Nation*13f,step);
                for (int j=0;j<segs.Count;j+=2)
                {
                    var leg=segs[j+1]-segs[j];
                    float distance=leg.Length();
                    while (offset < distance)
                    {
                        var at=segs[j]+leg*(offset/distance);
                        DrawCircle(at,3.5f/map.Zoom,MapPalette.RoutesBlue14);
                        DrawCircle(at,2.1f/map.Zoom,c.Lightened(0.32f));
                        offset+=step;
                    }
                    offset-=distance;
                }
            }
        }
    }
}
