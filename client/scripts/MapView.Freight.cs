using System.Collections.Generic;
using Godot;

namespace Meridian.Client;

public partial class MapView
{
    // Decorative movement only. Never add contacts, pathfind, change a convoy or feed the simulation clock.
    private partial class FreightLayer(MapView map) : Node2D
    {
        private readonly List<(Vector2 From, Vector2 To, float Phase, int Cars)> _links = new();
        private object? _network;
        private ulong _frame;
        private bool _active;

        public override void _Process(double delta)
        {
            bool active = map.DetailLevel >= 2 && map.ShowCities && map.UrbanMode
                && map.Zoom >= 4 && map._snap.Urban != null;
            ulong frame = Time.GetTicksMsec() / (map.DetailLevel == 3 ? 50ul : 83ul);
            if (active != _active || (active && frame != _frame)) QueueRedraw();
            _frame = frame;
            _active = active;
        }

        public override void _Draw()
        {
            if (!_active || map._snap.Urban is not { } u) return;
            if (!ReferenceEquals(_network,u))
            {
                _network = u;
                _links.Clear();
                foreach (var link in u.Links)
                {
                    if (link.Grade != 2) continue;
                    int a = link.A-1, b = link.B-1;
                    if (u.UrbanPopulation[a] <= 0 || u.UrbanPopulation[b] <= 0) continue;
                    var from = map.ProvinceCentre(link.A);
                    var to = map.Near(from,map.ProvinceCentre(link.B));
                    double ratio = (u.IndustrialKm2[a] + u.IndustrialKm2[b]) /
                        System.Math.Max(0.01, u.FootprintKm2[a] + u.FootprintKm2[b]);
                    _links.Add((from,to,Mathf.PosMod(a*0.413f+b*0.732f,1f),ratio > 0.15 ? 3 : 1));
                }
            }
            float z = map.Zoom;
            var view = (GetCanvasTransform().AffineInverse() * GetViewportRect()).Grow(20/z);
            float seconds = Time.GetTicksMsec()/1000f;
            foreach (var (from,to,phase,cars) in _links)
            {
                float px = from.DistanceTo(to)*z;
                if (px < 68) continue;
                float t = Mathf.PosMod(seconds * 5.6f / from.DistanceTo(to) + phase,1);
                var point = from.Lerp(to,t);
                if (!map.InWorldView(view,point)) continue;
                float fade = Mathf.SmoothStep(0,0.13f,Mathf.Min(t,1-t));
                DrawSetTransform(point,(to-from).Angle(),Vector2.One/z);
                for (int i=0;i<cars;i++)
                {
                    float x = -i*5;
                    DrawRect(new Rect2(x-2.4f,-1,4.9f,3.2f),new Color(MapPalette.FreightBlue9,fade*0.82f));
                    DrawRect(new Rect2(x-2,-1,4,1.8f),new Color(i==0 ? MapPalette.FreightCab : MapPalette.FreightCar,fade));
                }
                DrawCircle(new(2.3f,0),1.1f,new Color(MapPalette.FreightGold83,fade));
            }
            DrawSetTransform(Vector2.Zero,0,Vector2.One);
        }
    }
}
