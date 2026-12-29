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

/// <summary>Armies, fleets and wings on the map.</summary>
public partial class MapView
{
    private partial class ArmyLayer(MapView map) : Node2D
    {
        public int Selected;
        public int[] Path = System.Array.Empty<int>();
        public int SelectedFleet;
        public int SelectedWing;
        private readonly List<(int Wing, Vector2 Pos)> _airTargets = new();

        public int WingAt(Vector2 point)
        {
            foreach (var (wing, pos) in _airTargets)
            {
                var d = (point - map.Near(point,pos)) * map.Zoom;
                if (d.LengthSquared() <= (Models ? 25*25 : 14*14) || (Models && !map.ModelsOnly && Mathf.Abs(d.X) <= 22 && d.Y is >= 16 and <= 46)) return wing;
            }
            return 0;
        }
        public int[] FleetPath = System.Array.Empty<int>();

        // Stacks: markers standing still in the same province (or sea zone) nest into one marker with a "+N" badge until
        // clicked open. Positions and the hit tests share this, so what is drawn is what is clickable.
        public int ExpandedArmyStack, ExpandedFleetStack;
        private readonly Dictionary<int, int> _stackSize = new(), _fleetStackSize = new();
        public int StackSize(int armyId) => _stackSize.GetValueOrDefault(armyId, 1);

        /// <summary>The army stacks (location → members, representative first) under the current rules.</summary>
        private List<(int Key, List<T> Members)> Stacks<T>(IEnumerable<T> items, System.Func<T, int> key, System.Func<T, bool> still,
            System.Func<T, int> rank)
        {
            var groups = new Dictionary<int, List<T>>();
            var order = new List<(int, List<T>)>();
            int loose = -1;
            foreach (var x in items)
            {
                // anything on the move stays on its own, so marching never hides inside a stack
                int k = still(x) ? key(x) : loose--;
                if (!groups.TryGetValue(k, out var list)) { groups[k] = list = new List<T>(); order.Add((k, list)); }
                list.Add(x);
            }
            foreach (var (_, list) in order) list.Sort((a, b) => rank(b).CompareTo(rank(a)));
            return order;
        }

        public IEnumerable<(FleetMarker Fleet, Vector2 Pos)> FleetPositions(MilitaryWorldSnapshot mw)
        {
            if (mw.Fleets.IsDefault) yield break;
            float spacing = (Models ? 70f : 48f) / map.Zoom;
            int me = map._snap.PlayerNation;
            _fleetStackSize.Clear();
            var stacks = Stacks(mw.Fleets.Where(f => f.Ships > 0), f => f.Zone, f => f.Next == 0,
                f => (f.Id == SelectedFleet ? 1_000_000 : 0) + (f.Owner == me ? 100_000 : 0) + f.Ships);
            foreach (var (key, members) in stacks)
            {
                bool open = members.Count == 1 || key == ExpandedFleetStack || members.Any(f => f.Id == SelectedFleet);
                for (int k = 0; k < (open ? members.Count : 1); k++)
                {
                    var f = members[k];
                    var pos = map.ZoneCentre(f.Zone);
                    if (f.Next > 0)
                    {
                        var next = map.ZoneCentre(f.Next);
                        pos = pos.Lerp(map.Near(pos,next), (float)f.Progress);
                    }
                    if (!open) _fleetStackSize[f.Id] = members.Count;
                    yield return (f, pos + (open ? Cluster(k, members.Count, spacing * (Models ? 1.2f : 1f), spacing * 0.75f) : Vector2.Zero));
                }
            }
        }

        /// <summary>
        /// Where the k-th of n markers sharing a spot goes: a compact grid centred on the spot (2 → side by side, 3-4 → 2×2,
        /// 5-9 → 3×3), so stacks stay over their own province or sea zone instead of trailing off onto neighbours.
        /// </summary>
        private static Vector2 Cluster(int k, int n, float sx, float sy)
        {
            if (n <= 1) return Vector2.Zero;
            int cols = (int)System.Math.Ceiling(System.Math.Sqrt(n));
            int rows = (n + cols - 1) / cols;
            int col = k % cols, row = k / cols;
            int inRow = row == rows - 1 ? n - row * cols : cols; // centre a short last row
            return new Vector2((col - (inRow - 1) / 2f) * sx, (row - (rows - 1) / 2f) * sy);
        }

        /// <summary>True when the zoom is close enough to draw unit models instead of counters.</summary>
        public bool Models => map.ShowUnitModels && map.Zoom >= map.DefFloat("client.unit_model_zoom") * 0.6f;

        // Spacing between markers sharing a province: counters or (wider) models.
        private float Spacing => (Models ? Mathf.Max(68f,map.ArmyModelRadius*2.1f) : 48f) / map.Zoom;

        public IEnumerable<(ArmyMarker Army, Vector2 Pos)> Positions(MilitaryWorldSnapshot mw)
        {
            float spacing = Spacing;
            int me = map._snap.PlayerNation;
            _stackSize.Clear();
            _battleFace.Clear();
            var stacks = Stacks(mw.Armies.Where(a => a.Units > 0), a => a.Location, a => a.Next == 0 || a.InBattle,
                a => (a.Id == Selected ? 1_000_000 : 0) + (a.Owner == me ? 100_000 : 0) + (a.InBattle ? 10_000 : 0) + a.Units);
            foreach (var (key, members) in stacks)
            {
                // A battle: never nested; the attackers line up on the left facing right, the defenders on the right.
                var battle = members.Any(a => a.InBattle) ? mw.Battles.FirstOrDefault(b => b.Province == members[0].Location) : null;
                if (battle != null)
                {
                    var left = members.Where(a => AttackerSide(mw, battle, a.Owner)).ToList();
                    var right = members.Where(a => !AttackerSide(mw, battle, a.Owner)).ToList();
                    var centre = map.ProvinceCentre(battle.Province);
                    float gap = spacing * (Models ? 0.8f : 0.6f);
                    foreach (var (side, dir) in new[] { (left, -1), (right, 1) })
                        for (int k = 0; k < side.Count; k++)
                        {
                            _battleFace[side[k].Id] = -dir;
                            yield return (side[k], centre + new Vector2(dir * gap, 0) + Cluster(k, side.Count, spacing * 0.8f, spacing * (Models ? 1.05f : 0.75f)));
                        }
                    continue;
                }
                bool open = members.Count == 1 || key == ExpandedArmyStack || members.Any(a => a.Id == Selected);
                for (int k = 0; k < (open ? members.Count : 1); k++)
                {
                    var a = members[k];
                    var pos = map.ProvinceCentre(a.Location);
                    if (a.Next > 0)
                    {
                        var next = map.ProvinceCentre(a.Next);
                        pos = pos.Lerp(map.Near(pos,next), (float)a.Progress * (a.AtSea ? 1f : 0.5f));
                    }
                    // Leave the capital ring visible. ArmyAt uses these same positions.
                    int holder = map.OwnerOf(a.Location);
                    bool atCapital = map.Mode == MapMode.Political && map.Zoom >= 1.4f &&
                        holder > 0 && map._snap.Nation(holder).Capital == a.Location;
                    float offset = atCapital ? (Models ? 48f : 21f) / map.Zoom : 0;
                    if (a.Next > 0) offset *= 1 - (float)a.Progress;
                    if (!open) _stackSize[a.Id] = members.Count;
                    var spread = open ? Cluster(k, members.Count, spacing, spacing * (Models ? 1.05f : 0.75f)) : Vector2.Zero;
                    yield return (a, pos + spread + new Vector2(0, offset));
                }
            }
        }

        private readonly Dictionary<int, int> _battleFace = new();

        /// <summary>Whether a nation fights on the attacking side of a battle (its own nation, or with it in one of its wars).</summary>
        private static bool AttackerSide(MilitaryWorldSnapshot mw, BattleRow b, int nation)
        {
            if (nation == b.Attacker) return true;
            if (nation == b.Defender) return false;
            foreach (var w in mw.Wars)
            {
                if (w.Attackers.Contains(b.Attacker)) { if (w.Attackers.Contains(nation)) return true; if (w.Defenders.Contains(nation)) return false; }
                if (w.Defenders.Contains(b.Attacker)) { if (w.Defenders.Contains(nation)) return true; if (w.Attackers.Contains(nation)) return false; }
            }
            return false;
        }

        /// <summary>
        /// Between the two lines of a battle: shell bursts (a flash, then a dirt cloud), and tracer across no man's land.
        /// Burst spots are hashed from the battle and the shell's cycle, so each battle looks different but stays stable on screen.
        /// </summary>
        private void BattleEffects(MilitaryWorldSnapshot mw, float now, Rect2 view)
        {
            float z = map.Zoom;
            float gap = Spacing * 0.8f;
            foreach (var b in mw.Battles)
            {
                var c = map.ProvinceCentre(b.Province);
                if (!map.InWorldView(view,c)) continue;
                DrawSetTransform(c, 0, Vector2.One / z);
                UnitModels.BattleBursts(this, now, gap * z, b.Province);
                DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
        }

        /// <summary>
        /// Movement: the ground behind a marching army shows its passage (boot prints for foot soldiers, twin track marks for
        /// vehicles), fading back toward where it set out; a dotted line runs ahead to where it is going.
        /// </summary>
        private void Trail(Vector2 from, Vector2 at, Vector2 to, string lead, Color col, bool ground)
        {
            from = map.Near(at,from); to = map.Near(at,to);
            UnitModels.Trail(this, from, at, to, lead is "armor" or "mechanized" or "artillery" or "air_defense", col, ground, map.Zoom);
        }

        /// <summary>Draws the "+N" badge (and a card edge behind the marker) on a nested stack.</summary>
        private void StackBadge(Vector2 pos, int n, Vector2 corner)
        {
            if (n <= 1) return;
            var font = ThemeDB.FallbackFont;
            DrawSetTransform(pos, 0, Vector2.One / map.Zoom);
            string text = "+" + (n - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var w = font.GetStringSize(text, HorizontalAlignment.Left, -1, 10);
            var box = new Rect2(corner - new Vector2(0, 7), new Vector2(w.X + 8, 14));
            DrawRect(box.Grow(1), MapPalette.ArmiesNavy9);
            DrawRect(box, MapPalette.ArmiesGold78);
            DrawString(font, box.Position + new Vector2(4, 11), text, HorizontalAlignment.Left, -1, 10, MapPalette.ArmiesBlue13);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        /// <summary>Opens the nested stack under a map point, if any; returns false when there is none.</summary>
        public bool HitCounter(Vector2 pos,Vector2 pt)
        {
            var d=(map.Near(pos,pt)-pos)*map.Zoom;
            return Mathf.Abs(d.X)<=22 && (Models ? !map.ModelsOnly && d.Y is >=15 and <=37 : Mathf.Abs(d.Y)<=12);
        }

        public bool ExpandAt(Vector2 pt)
        {
            if (map.Contacts is not { } mw) return false;
            float r = (Models ? map.ArmyModelRadius : map.DefFloat("client.army_marker_px") * 1.6f) / map.Zoom;
            foreach (var (a, pos) in Positions(mw))
                if (StackSize(a.Id) > 1 && (map.Near(pt,pos).DistanceTo(pt) <= r || HitCounter(pos,pt))) { ExpandedArmyStack = a.Location; ExpandedFleetStack = 0; QueueRedraw(); return true; }
            foreach (var (f, pos) in FleetPositions(mw))
                if (_fleetStackSize.GetValueOrDefault(f.Id, 1) > 1 && (map.Near(pt,pos).DistanceTo(pt) <= r || HitCounter(pos,pt))) { ExpandedFleetStack = f.Zone; ExpandedArmyStack = 0; QueueRedraw(); return true; }
            return false;
        }

        private Color ColourOf(int owner)
        {
            var s = map._snap;
            int me = s.PlayerNation;
            if (owner == me) return map.DefColor("client.army_own_color");
            if (me > 0 && s.PlayerMilitary is { } pm)
            {
                foreach (var w in pm.Wars)
                {
                    if (w.Enemies.Contains(owner)) return map.DefColor("client.army_enemy_color");
                    if (w.Allies.Contains(owner)) return map.DefColor("client.army_ally_color");
                }
            }
            return map.DefColor("client.army_other_color");
        }

        // Screen-space silhouettes keep the count legible at every camera scale.
        private static readonly Vector2[] Ship =
        {
            new(-8, 0), new(-4, 0), new(-4, -2), new(-1, -2), new(-1, -4),
            new(1, -4), new(1, -1), new(5, -1), new(5, 0), new(8, 0), new(5, 3), new(-6, 3)
        };
        private static readonly Vector2[] Plane =
        {
            new(0, -5), new(1, -2), new(7, 1), new(7, 2), new(1, 1),
            new(1, 3), new(3, 5), new(-3, 5), new(-1, 3), new(-1, 1),
            new(-7, 2), new(-7, 1), new(-1, -2)
        };

        private void Badge(Vector2 center, float radius, Color fill, Color edge, bool selected)
        {
            var box = new Rect2(center - new Vector2(radius, 12), new Vector2(radius * 2, 24));
            DrawRect(box.Grow(1.5f), MapPalette.ArmiesNavy9S54);
            DrawRect(box, fill);
            DrawRect(box, selected ? Colors.White : edge, false, selected ? 2.2f : 1.2f);
        }

        // Shown positions glide toward the snapshot positions so marching looks continuous between ticks.
        private readonly Dictionary<int, Vector2> _shown = new();
        private readonly Dictionary<int, int> _facing = new();
        private float _dt;
#if MERIDIAN_UI_TESTS
        public double ProbeTime => _motionTime;
#endif
        private double _motionTime = .35, _sampleBudget, _lastMotion;
        private bool _running;
        private Rect2 _drawnView;

        public override void _Process(double delta)
        {
            if (map.Contacts is null) return;
            // Static counters and paused models scroll with the world. Refill
            // them at the edge of the pre-drawn margin, including seam jumps.
            var window = GetCanvasTransform().AffineInverse() * GetViewportRect();
            if (!_drawnView.Encloses(window)) QueueRedraw();
            if (!Models) return;
            if (_pending.Count>0)
            {
                foreach(var (key,kind) in _pending) MakePiece(key,kind);
                _pending.Clear();
                QueueRedraw();
            }
            bool running = map.AnimateUnits && !map._snap.Paused;
            bool redraw = running != _running;
            _running = running;
            if (running)
            {
                // Keep fractional frames and cap catch-up after a window stall.
                double step = System.Math.Min(delta, .1);
                _motionTime += step;
                _sampleBudget += step;
                double interval = 1.0 / (map.DetailLevel == 3 ? 60 : 30);
                if (_sampleBudget + 1e-7 >= interval)
                {
                    _sampleBudget = System.Math.Max(0, _sampleBudget - interval) % interval;
                    redraw = true;
                }
            }
            if (redraw) QueueRedraw();
        }

        // Build only visible class/pose pairs. The fallback is drawn during first allocation.
        private readonly Dictionary<string,string> _pending = new();
        private readonly Dictionary<string,(Control Actor,SubViewport Stage, Node3D Mesh, Texture2D Image)> _pieces = new();
        private readonly Dictionary<string,float> _frames = new();
        private PackedScene? _scene;

        private void MakePiece(string key,string kind)
        {
            _scene ??= GD.Load<PackedScene>("res://scenes/Inspection.tscn");
            var actor = _scene.Instantiate<Control>();
            actor.Visible = false;
            AddChild(actor);
            var stage = actor.Call("prepare_piece",kind,key.EndsWith("/Moving", System.StringComparison.Ordinal),
                key.EndsWith("/Firing", System.StringComparison.Ordinal)).AsGodotObject() as SubViewport;
            var mesh = actor.Get("root").AsGodotObject() as Node3D;
            if(stage==null || mesh==null){actor.QueueFree();return;}
            _pieces[key]=(actor,stage,mesh,stage.GetTexture());
        }

        private Texture2D? Piece(string kind,float now,UnitModels.Pose pose=UnitModels.Pose.Idle)
        {
            if(DisplayServer.GetName()=="headless" || !System.Array.Exists(UnitModels.Classes,c=>c==kind)) return null;
            if(!map.AnimateUnits)pose=UnitModels.Pose.Idle;
            string key=pose==UnitModels.Pose.Idle ? kind : kind+"/"+pose;
            if(!_pieces.TryGetValue(key,out var piece))
            {
                _pending[key]=kind;
                return null;
            }
            bool moving=pose!=UnitModels.Pose.Idle;
            // The redraw clock already limits detail to 30/60 Hz. A second 14/24
            // Hz gate caused an uneven cadence. Render each shared pose once per draw.
            float frame = moving ? now : -1f;
            if(!_frames.TryGetValue(key,out var previous) || frame!=previous)
            {
                _frames[key]=frame;
                if(kind.StartsWith("air/",System.StringComparison.Ordinal))
                    piece.Mesh.Rotation=new Vector3(moving ? 0.22f*Mathf.Sin(now*1.14f)+0.054f*Mathf.Sin(now*2.28f) : 0,0,
                        moving ? 0.036f*Mathf.Sin(now*1.14f-0.6f) : 0);
                else if(moving) piece.Actor.Call("motion",now,pose==UnitModels.Pose.Firing,
                    pose==UnitModels.Pose.Moving ? 1f : 0f,pose==UnitModels.Pose.Moving ? now : 0f);
                piece.Stage.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
            }
            return piece.Image;
        }

        private void DrawFormation(string kind, UnitModels.Pose pose, float now, float seed, Color dress, Color side, UnitModels.Sky sky)
        {
            var texture = Piece(kind, now, pose);
            if (texture == null)
            {
                UnitModels.Land(this, kind, pose, now, seed, dress, side, sky);
                return;
            }
            float t = now + seed * 3.7f;
            float width = Mathf.Clamp(38f + (map.Zoom - 3f) * 2.5f, 38f, 54f);
            var tint = dress == ContractorBody ? MapPalette.ArmiesGrey66 : Colors.White;
            if (sky == UnitModels.Sky.Snow) tint *= MapPalette.ArmiesGrey125;
            if (sky == UnitModels.Sky.Rain) tint *= MapPalette.ArmiesNavy81;
            // The shared rig already applies body weight and barrel recoil. Keep
            // effects in phase with its clock, without shifting the whole sprite.
            UnitModels.PieceEffects(this, pose, pose==UnitModels.Pose.Firing ? now : t, side, sky, map.ShowWarEffects);
            float rise = pose == UnitModels.Pose.Idle && map.AnimateUnits &&
                (kind is "infantry" or "special_forces") ? 0.26f*Mathf.Sin(t*2.43f) : 0;
            var rect = new Rect2(-width/2, 6 - width*0.75f - rise, width, width*0.75f+rise);
            DrawTextureRect(texture, new Rect2(rect.Position + new Vector2(0.85f,1.1f),rect.Size),false,MapPalette.ArmiesNavy7);
            DrawTextureRect(texture, rect, false, tint);
        }

        private Vector2 Smooth(int id, Vector2 target)
        {
            if (!_shown.TryGetValue(id, out var p)) p = target;
            p = map.Near(target,p);
            if (p.DistanceTo(target) > 60f / map.Zoom * 10f) p = target;
            p = map.AnimateUnits && !map._snap.Paused ? p.Lerp(target, 1 - Mathf.Exp(-_dt * 4f)) : target;
            _shown[id] = p;
            return p;
        }

        private int Facing(int id, float dx)
        {
            if (Mathf.Abs(dx) > 1e-4f) _facing[id] = dx < 0 ? -1 : 1;
            return _facing.TryGetValue(id, out int f) ? f : 1;
        }

        private static float Seed(int id) => (id * 0.6180339f) % 1f;

        private Rect2 VisibleRect()
        {
            var r = GetCanvasTransform().AffineInverse() * GetViewportRect();
            return r.Grow(map.DefFloat("client.unit_model_px") * 2 / map.Zoom);
        }

        private void DrawModel(Vector2 pos, int face, System.Action draw, float pitch = 0)
        {
            float s = map.DefFloat("client.unit_model_px") / 30f / map.Zoom;
            DrawSetTransform(pos + new Vector2(0, 8f / map.Zoom), 0, new Vector2(s, s));
            UnitModels.Shadow(this, 15);
            DrawSetTransform(pos + new Vector2(0, 8f / map.Zoom), pitch * face, new Vector2(face * s, s));
            draw();
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        /// <summary>The count tag under a model: number, strength bar, and outlines for selection and battle.</summary>
        private static readonly Color ContractorBody = MapPalette.ArmiesGrey17;

        /// <summary>Corporate contractors: a black-and-gold PMC tag under the marker (a shield when on guard duty).</summary>
        private void ContractorTag(Vector2 pos, Vector2 offset, bool guard)
        {
            var font = ThemeDB.FallbackFont;
            DrawSetTransform(pos, 0, Vector2.One / map.Zoom);
            const string text = "PMC";
            var w = font.GetStringSize(text, HorizontalAlignment.Left, -1, 9);
            float extra = guard ? 9 : 0;
            var box = new Rect2(offset.X - (w.X + extra) / 2 - 3, offset.Y - 6, w.X + extra + 6, 12);
            var gold = MapPalette.ArmiesGold60;
            DrawRect(box, MapPalette.ArmiesGrey7);
            DrawRect(box, gold, false, 1f);
            DrawString(font, new Vector2(box.Position.X + 3, offset.Y + 3.5f), text, HorizontalAlignment.Left, -1, 9, gold);
            if (guard)
            {
                var c = new Vector2(box.End.X - 7, offset.Y);
                DrawColoredPolygon(new[] { c + new Vector2(-3.5f, -4), c + new Vector2(3.5f, -4), c + new Vector2(3.5f, 0), c + new Vector2(0, 4.5f), c + new Vector2(-3.5f, 0) }, gold);
            }
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        // Screen-space tactical symbol, strength and (for land formations) morale.
        private void Chip(Vector2 pos,int count,double strength,Color col,bool selected,bool battle,bool retreating,
            string kind,int owner,bool moving=false,double morale=-1,int rank=0,double supply=1,float now=0,bool model=true)
        {
            var font=Ui.UiTheme.Bold ?? ThemeDB.FallbackFont;
            DrawSetTransform(pos,0,Vector2.One/map.Zoom);
            var rim=selected?MapPalette.ArmiesGold82:battle?MapPalette.ArmiesOrange67S100:col.Lerp(Colors.White,0.27f);
            if(model && (selected || battle))
                for(int j=0;j<4;j++)
                {
                    float arc=j*Mathf.Pi*0.5f+0.2f;
                    DrawArc(Vector2.Zero,26,arc,arc+1.17f,14,MapPalette.ArmiesBlue8,4,true);
                    DrawArc(Vector2.Zero,26,arc,arc+1.17f,14,rim,2,true);
                }
            if(!model || !map.ModelsOnly)
            {
                float y=model?15:-11;
                var box=new Rect2(-21,y,42,21);
                var white=MapPalette.ArmiesGold91;
                DrawRect(box.Grow(1.5f),MapPalette.ArmiesBlue4);
                DrawRect(box,MapPalette.ArmiesBlue9);
                DrawRect(box,rim,false,selected||battle?2:1);
                DrawRect(new Rect2(-20,y+1,4,15),owner>0?map.PoliticalInk(owner):col);
                Vector2 c=new(-8,y+8.5f);
                void Stroke(float x,float h,float u,float v)=>DrawLine(c+new Vector2(x,h),c+new Vector2(u,v),white,1.25f,true);
                if(kind.StartsWith("sea/",System.StringComparison.Ordinal))
                {
                    Stroke(-6,0,-3,3); Stroke(-3,3,4,3); Stroke(4,3,6,0); Stroke(-6,0,6,0); Stroke(0,-4,0,0);
                }
                else if(kind.StartsWith("air/",System.StringComparison.Ordinal))
                {Stroke(-6,2,0,-3);Stroke(0,-3,6,2);Stroke(0,-4,0,4);}
                else if(kind=="artillery") DrawCircle(c,3,white);
                else if(kind=="air_defense") DrawArc(c+new Vector2(0,3),5,Mathf.Pi,Mathf.Tau,12,white,1.4f,true);
                else
                {
                    if(kind is "armor" or "mechanized")
                    {
                        DrawArc(c+new Vector2(-3,0),3,Mathf.Pi/2,1.5f*Mathf.Pi,8,white,1.25f,true);
                        DrawArc(c+new Vector2(3,0),3,-Mathf.Pi/2,Mathf.Pi/2,8,white,1.25f,true);
                        Stroke(-3,-3,3,-3);Stroke(-3,3,3,3);
                    }
                    else DrawRect(new Rect2(c-new Vector2(6,4),new Vector2(12,8)),white,false,1);
                    if(kind!="armor"){Stroke(-5,-3,5,3);Stroke(5,-3,-5,3);}
                }
                string text=count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                DrawString(font,new Vector2(0,y+13),text,HorizontalAlignment.Center,19,count>=100?10:12,white);
                void Meter(float dy,double fraction,Color ink)
                {
                    DrawRect(new Rect2(-20,y+dy,40,2),MapPalette.ArmiesBlue27);
                    DrawRect(new Rect2(-20,y+dy,40*Mathf.Clamp((float)fraction,0,1),2),ink);
                }
                Meter(16,strength,strength<0.4?MapPalette.ArmiesOrange68:MapPalette.ArmiesTeal65);
                if(morale>=0)Meter(19,morale,MapPalette.ArmiesBlue72);
                if(moving||retreating)
                {
                    int d=retreating?-1:1;
                    var tone=retreating?MapPalette.ArmiesOrange71:white;
                    DrawLine(new(22*d,y+4),new(26*d,y+8),tone,2,true);
                    DrawLine(new(26*d,y+8),new(22*d,y+12),tone,2,true);
                }
                if(rank>0 && !moving && !retreating)UnitModels.Chevrons(this,new Vector2(26,y+13),rank);
                if(supply<0.5)UnitModels.SupplyWarning(this,new Vector2(-27,y+6),supply,now);
            }
            DrawSetTransform(Vector2.Zero,0,Vector2.One);
        }

        /// <summary>
        /// Supply lines in model view: for our armies abroad (and the selected army), the line from the depot with convoys on it,
        /// raided legs red. The route mixes provinces (positive) and sea zones (negative).
        /// </summary>
        private void DrawSupplyLines(MilitaryWorldSnapshot mw, int me, float now, Rect2 view)
        {
            float z = map.Zoom;
            foreach (var a in mw.Armies)
            {
                if (a.SupplyRoute.IsDefaultOrEmpty || a.SupplyRoute.Length < 2) continue;
                if (a.Owner != me && a.Id != Selected) continue;
                var col = ColourOf(a.Owner);
                for (int i = 0; i < a.SupplyRoute.Length - 1; i++)
                {
                    int x = a.SupplyRoute[i], y = a.SupplyRoute[i + 1];
                    var p = x > 0 ? map.ProvinceCentre(x) : map.ZoneCentre(-x);
                    var q = y > 0 ? map.ProvinceCentre(y) : map.ZoneCentre(-y);
                    q = map.Near(p,q);
                    if (!map.InWorldView(view,p) && !map.InWorldView(view,q)) continue;
                    bool sea = x < 0 || y < 0;
                    bool raided = !a.SupplyRaided.IsDefault && a.SupplyRaided.Contains(i);
                    UnitModels.SupplyLeg(this, p, q, sea, raided, now, a.Id * 31 + i, col, z);
                }
            }
        }

        public override void _Draw()
        {
            _airTargets.Clear();
            if (map.Contacts is not { } mw) return;
            _dt = (float)System.Math.Min(_motionTime - _lastMotion, 1);
            _lastMotion = _motionTime;
            float z = map.Zoom;
            float px = map.DefFloat("client.army_marker_px") / z;
            int me = map._snap.PlayerNation;
            bool showAll = z >= map.DefFloat("client.army_min_zoom") &&
                (map.Mode != MapMode.Political || z >= 2f);
            var font = ThemeDB.FallbackFont;

            Rect2? labelSpace = null;
            // Pin national aggregates to the capital only in thematic modes.
            // These are national totals. The simulation assigns no local plant sites.
            if(me>0 && z>=2.5f && (map.Mode is MapMode.Economy or MapMode.Supply) && map._snap.Nation(me).Capital>0)
            {
                var centre=map.ProvinceCentre(map._snap.Nation(me).Capital);
                if(map.InWorldView(VisibleRect(),centre))
                {
                    var industry=map._snap.Industry;
                    var logistics=map._snap.Logistics;
                    bool economic=map.Mode==MapMode.Economy;
                    if(economic ? industry!=null : logistics!=null)
                    {
                        float coverage=(float)(economic?industry!.Fill:logistics!.Sustainability);
                        var tint=(coverage<0.75f?MapPalette.ArmiesOchre73:MapPalette.ArmiesCyan67);
                        string heading=economic?"NATIONAL INDUSTRY":"NATIONAL SUPPLY";
                        string reading=economic?$"{coverage:P0} filled   •   {industry!.Projects.Length} projects":$"{coverage:P0} sustain   •   {logistics!.LevelName}";
                        float width=Mathf.Max(184,font.GetStringSize(reading,HorizontalAlignment.Left,-1,13).X+28);
                        DrawSetTransform(centre,0,Vector2.One/z);
                        var panel=new Rect2(-width-114,-133,width,58);
                        labelSpace = new Rect2(centre + panel.Position/z, panel.Size/z).Grow(44f/z);
                        DrawLine(new(-14,-14),new(-114,-84),MapPalette.ArmiesBlue8S62,4,true);
                        DrawLine(new(-14,-14),new(-114,-84),tint,1,true);
                        DrawRect(panel,MapPalette.ArmiesBlue10);
                        DrawRect(panel,MapPalette.ArmiesBlue39,false,1);
                        DrawString(font,panel.Position+new Vector2(12,18),heading+"   /   F4",HorizontalAlignment.Left,-1,11,tint);
                        DrawString(font,panel.Position+new Vector2(12,37),reading,HorizontalAlignment.Left,-1,13,MapPalette.ArmiesGold88);
                        var track=new Rect2(panel.Position+new Vector2(12,46),new Vector2(width-24,4));
                        DrawRect(track,MapPalette.ArmiesBlue28);
                        DrawRect(new Rect2(track.Position,new Vector2(track.Size.X*Mathf.Clamp(coverage,0,1),4)),tint);
                        DrawSetTransform(Vector2.Zero,0,Vector2.One);
                    }
                }
            }

            if(map._snap.Strategy is {} desk)
            {
                foreach(var incident in desk.Crises.Where(c=>c.Place>0))
                {
                    var focusPoint=map.ProvinceCentre(incident.Place);
                    float pulse=(float)(_motionTime % 2.4 / 2.4);
                    Color alert=(incident.Easing?MapPalette.ArmiesCyan61:incident.Closed?MapPalette.ArmiesOrange67:MapPalette.ArmiesOchre75);
                    DrawArc(focusPoint,(22+17*pulse)/z,0,Mathf.Tau,48,new Color(alert,1-pulse),2/z,true);
                    DrawArc(focusPoint,22/z,0,Mathf.Tau,48,MapPalette.ArmiesBlue7,4/z,true);
                    DrawArc(focusPoint,22/z,0,Mathf.Tau,48,alert,1.6f/z,true);
                    foreach(int sign in new[]{1,-1})
                        DrawLine(focusPoint+new Vector2(sign*18,0)/z,focusPoint+new Vector2(sign*29,0)/z,alert,3/z,true);
                    if(z>=2.25f && map.Mode is MapMode.Political or MapMode.Supply or MapMode.Resources or MapMode.Economy)
                    {
                        string title=(incident.Closed?incident.Gate+" closed":incident.Title).ToUpperInvariant();
                        string change=incident.Good+"  "+(incident.Cleared?incident.Change.ToString("+0.0%;-0.0%;0.0%"):"Pending")+"    /    F2";
                        float width=Mathf.Max(font.GetStringSize(title,HorizontalAlignment.Left,-1,12).X,
                            font.GetStringSize(change,HorizontalAlignment.Left,-1,12).X)+28;
                        DrawSetTransform(focusPoint,0,Vector2.One/z);
                        var plaque=new Rect2(new Vector2(48,-71),new Vector2(width,46));
                        DrawLine(new(16,-16),new(48,-48),alert,1.5f,true);
                        DrawRect(new Rect2(plaque.Position+new Vector2(1,3),plaque.Size),MapPalette.ArmiesBlue6);
                        DrawRect(plaque,MapPalette.ArmiesBlue10S69);
                        DrawRect(plaque,new Color(alert,.52f),false,1);
                        DrawRect(new Rect2(48,-71,3,46),alert);
                        DrawString(font,new(62,-52),title,HorizontalAlignment.Left,-1,12,alert);
                        DrawString(font,new(62,-35),change,HorizontalAlignment.Left,-1,12,MapPalette.ArmiesGold87);
                        DrawSetTransform(Vector2.Zero,0,Vector2.One);
                    }
                }
                Vector2? last=null;
                foreach(int objective in desk.Command.Objectives)
                {
                    var point=map.ProvinceCentre(objective);
                    var tint=MapPalette.ArmiesCyan74;
                    if(last.HasValue)
                        DrawDashedLine(last.Value,map.Near(last.Value,point),tint,1.8f/z,8/z);
                    DrawArc(point,15/z,0,Mathf.Tau,32,tint,2/z,true);
                    last=point;
                }
            }
            if (Selected != 0 && Path.Length > 0 && mw.Armies.FirstOrDefault(a => a.Id == Selected) is { } sel)
            {
                var segs = new List<Vector2>();
                var prev = map.ProvinceCentre(sel.Location);
                foreach (var step in Path)
                {
                    var next = map.ProvinceCentre(System.Math.Abs(step)); // negative: a sea leg
                    segs.Add(prev); segs.Add(map.Near(prev,next));
                    prev = next;
                }
                if (segs.Count > 0) DrawMultiline(segs.ToArray(), map.DefColor("client.army_path_color"), 2.5f / z);
            }
            if (!Models)
                foreach (var b in mw.Battles)
                {
                    var c = map.ProvinceCentre(b.Province);
                    DrawCircle(c, px * 2.2f, MapPalette.ArmiesRed55Alpha35);
                }
            if (!mw.Conflicts.IsDefault)
            {
                // border conflicts: a cross on each contested province
                var cc = map.DefColor("client.conflict_color");
                float r = px * 0.9f;
                foreach (var cf in mw.Conflicts)
                    foreach (var prov in cf.Zone)
                    {
                        var c = map.ProvinceCentre(prov);
                        DrawLine(c + new Vector2(-r, -r), c + new Vector2(r, r), cc, 2f / z);
                        DrawLine(c + new Vector2(-r, r), c + new Vector2(r, -r), cc, 2f / z);
                    }
            }
            if (mw.Brakes is { } brk)
            {
                // unrecognized annexations: a diamond; insurgents: a filled dot
                var uc = map.DefColor("client.unrecognized_color");
                var ic = map.DefColor("client.insurgency_color");
                float r = px * 0.8f;
                foreach (var a in brk.Annexations)
                {
                    var c = map.ProvinceCentre(a.Province);
                    DrawPolyline(new[] { c + new Vector2(0, -r), c + new Vector2(r, 0), c + new Vector2(0, r), c + new Vector2(-r, 0), c + new Vector2(0, -r) }, uc, 1.5f / z);
                }
                foreach (var prov in brk.Insurgent) DrawCircle(map.ProvinceCentre(prov), px * 0.45f, ic);
            }
            if (!mw.Blockaded.IsDefault && showAll)
            {
                var bc = map.DefColor("client.blockade_color");
                foreach (var prov in mw.Blockaded) DrawArc(map.ProvinceCentre(prov), px * 1.1f, 0, Mathf.Tau, 16, bc, 1.6f / z);
            }
            if (SelectedFleet != 0 && FleetPath.Length > 0 && !mw.Fleets.IsDefault && mw.Fleets.FirstOrDefault(f => f.Id == SelectedFleet) is { } selF)
            {
                var segs = new List<Vector2>();
                var prev = map.ZoneCentre(selF.Zone);
                foreach (var zid in FleetPath)
                {
                    var next = map.ZoneCentre(zid);
                    segs.Add(prev); segs.Add(map.Near(prev,next));
                    prev = next;
                }
                if (segs.Count > 0) DrawMultiline(segs.ToArray(), map.DefColor("client.fleet_route_color"), 2.5f / z);
            }
            bool models = Models;
            _drawnView = (GetCanvasTransform().AffineInverse() * GetViewportRect()).Grow(96f/z);
            var view = _drawnView.Grow(Mathf.Max(160f, map.DefFloat("client.unit_model_px") * 2) / z);
            // Freeze the current phase on pause, including aircraft, wakes and supply.
            float now = map.AnimateUnits ? (float)_motionTime : 0.35f;
            foreach (var (f, pos) in FleetPositions(mw))
            {
                if ((!showAll && f.Owner != me) || !map.InWorldView(view,pos)) continue;
                var col = ColourOf(f.Owner);
                if (models)
                {
                    var shown = Smooth(-f.Id, pos);
                    if (f.Next > 0) Trail(map.ZoneCentre(f.Zone), shown, map.ZoneCentre(f.Next), "", col, false);
                    int face = Facing(-f.Id, f.Next > 0 ? map.Near(map.ZoneCentre(f.Zone),map.ZoneCentre(f.Next)).X - map.ZoneCentre(f.Zone).X : 0);
                    bool rough = map.RoughSea(f.Zone);
                    DrawModel(shown, face, () => UnitModels.Ship(this, f.Lead, f.Next > 0 && map.AnimateUnits ? UnitModels.Pose.Moving : UnitModels.Pose.Idle,
                        now, Seed(f.Id), col, rough, Piece("sea/" + f.Lead, now)), UnitModels.ShipPitch(now, Seed(f.Id), rough));
                    Chip(shown, f.Ships, f.Strength, col, f.Id == SelectedFleet, false, f.Retreating,"sea/"+f.Lead,f.Owner,f.Next>0);
                    StackBadge(shown, _fleetStackSize.GetValueOrDefault(f.Id, 1), new Vector2(14, -6));
                    continue;
                }
                Chip(pos,f.Ships,f.Strength,col,f.Id==SelectedFleet,false,f.Retreating,"sea/"+f.Lead,f.Owner,f.Next>0,model:false);
                if(f.Carriers)DrawCircle(pos+new Vector2(18,-11)/z,3/z,MapPalette.ArmiesGold72);
                StackBadge(pos,_fleetStackSize.GetValueOrDefault(f.Id,1),new Vector2(15,-13));
            }
            var placed = Positions(mw).ToList(); // Also reserve ground markers before laying out airbases.
            if (models && !mw.AirWings.IsDefault)
            {
                var occupied = placed.Where(x => (showAll || x.Army.Owner == me) && map.InWorldView(view,x.Pos))
                    .Select(x => x.Pos).ToList();
                AirModels(mw, false, now, showAll, view, occupied, labelSpace);
            }
            if (!models && !mw.AirWings.IsDefault && me > 0)
            {
                // Our air wings: an aircraft above their base (or army) with the squadron count.
                var slot = new Dictionary<int, (int Count, int Next)>();
                foreach (var wing in mw.AirWings)
                    if (wing.Owner == me && wing.Size != 0)
                        slot[wing.Location] = (slot.GetValueOrDefault(wing.Location).Count + 1, 0);
                float P = map.DefFloat("client.air_marker_px");
                var col = map.DefColor("client.army_own_color");
                foreach (var w in mw.AirWings)
                {
                    if (w.Owner != me || w.Size == 0) continue;
                    var (count, k) = slot[w.Location];
                    slot[w.Location] = (count, k + 1);
                    var pos = map.ProvinceCentre(w.Location);
                    // Do not let a single airbase cover a continent. Keep the hit test at the drawn centre.
                    var offset = count <= 3 ? new Vector2(k * 46, -P * 2.8f)
                        : new Vector2(57 + 46 * (k % 3), 28 * (k / 3 - ((count - 1) / 3) * .5f));
                    var badge = pos + offset / z;
                    if (!map.InWorldView(view,badge)) continue;
                    Chip(badge,w.Size,w.Strength,col,w.Id==SelectedWing,false,false,"air/"+w.Role,w.Owner,w.Mission is not ("none" or ""),model:false);
                    _airTargets.Add((w.Id,badge));
                }
            }
            var body = map.DefColor("client.unit_model_color");
            if (models) DrawSupplyLines(mw, me, now, view);
            if (models && !mw.Battles.IsDefault) BattleEffects(mw, now, view);
            foreach (var (a, pos) in placed)
            {
                if ((!showAll && a.Owner != me) || !map.InWorldView(view,pos)) continue;
                var col = ColourOf(a.Owner);
                if (models && !a.AtSea)
                {
                    var shown = Smooth(a.Id, pos);
                    float dx = 0;
                    if (a.Next > 0)
                    {
                        dx = map.ProvinceCentre(a.Next).X - map.ProvinceCentre(a.Location).X;
                        if (Mathf.Abs(dx) > map._geo.Width / 2) dx = -dx;
                    }
                    int face = _battleFace.TryGetValue(a.Id, out int bf) ? bf : Facing(a.Id, dx);
                    var pose = a.InBattle && map.AnimateUnits ? UnitModels.Pose.Firing : a.Next > 0 && map.AnimateUnits ? UnitModels.Pose.Moving : UnitModels.Pose.Idle;
                    if (a.Next > 0 && !a.InBattle) Trail(map.ProvinceCentre(a.Location), shown, map.ProvinceCentre(a.Next), a.Lead, col, !a.AtSea);
                    var sky = map.SkyAt(a.Location);
                    var dress = a.Contractor != 0 ? ContractorBody : body;
                    DrawModel(shown, face, () => DrawFormation(a.Lead, pose, now, Seed(a.Id), dress, col, sky));
                    Chip(shown, a.Units, a.Strength, col, a.Id == Selected, a.InBattle, a.Retreating,a.Lead,a.Owner,a.Next>0,a.Morale, UnitModels.Rank(a.Experience), a.AtSea ? 1 : a.Supply, now);
                    if (a.Contractor != 0) ContractorTag(shown, new Vector2(0, map.ModelsOnly?19:44), a.Guard);
                    StackBadge(shown, StackSize(a.Id), new Vector2(16, -10));
                    continue;
                }
                Chip(pos,a.Units,a.Strength,col,a.Id==Selected,a.InBattle,a.Retreating,
                    a.AtSea?"sea/transport":a.Lead,a.Owner,a.Next>0,a.Morale,UnitModels.Rank(a.Experience),a.AtSea?1:a.Supply,now,false);
                StackBadge(pos,StackSize(a.Id),new Vector2(15,-13));
                if (a.Contractor != 0) ContractorTag(pos, new Vector2(0, 20), a.Guard);
            }
            if (models && !mw.AirWings.IsDefault) AirModels(mw, true, now, showAll, view);
        }

        private static readonly Vector2[] ApronOffsets = {
            new(-60,-20), new(60,-24), new(0,-78), new(-78,-61), new(78,-61), new(-89,34), new(89,34), new(0,-132)
        };

        /// <summary>
        /// Air wings as models: wings without a mission are parked on an apron beside their base; wings on a mission circle
        /// overhead with contrails, their shadows on the ground and the mission below them (bombs, strafing, supply drops).
        /// Called twice: parked wings under the armies, flying wings over them.
        /// </summary>
        private void AirModels(MilitaryWorldSnapshot mw, bool flyingPass, float now, bool showAll, Rect2 view, List<Vector2>? occupied=null, Rect2? labelSpace=null)
        {
            int me = map._snap.PlayerNation;
            float z = map.Zoom;
            float unit = map.DefFloat("client.unit_model_px") / 30f;
            float s = unit * 0.85f / z;
            var outline = MapPalette.ArmiesBlue8Alpha85;
            var slot = new Dictionary<int, int>();
            // parked wings at one base nest into a single apron with a "+N" badge
            var parked = new Dictionary<int, int>();
            foreach (var w in mw.AirWings)
                if (w.Size > 0 && (showAll || w.Owner == me) && (w.Mission is "none" or "")) parked[w.Location] = parked.GetValueOrDefault(w.Location) + 1;
            var parkedShown = new HashSet<int>();
            foreach (var w in mw.AirWings)
            {
                if (w.Size == 0 || (!showAll && w.Owner != me)) continue;
                bool flying = w.Mission != "none" && w.Mission != "";
                if (!flying && !parkedShown.Add(w.Location)) continue;
                int k = 0;
                if (flying) { slot.TryGetValue(w.Location, out k); slot[w.Location] = k + 1; }
                if (flying != flyingPass) continue;
                var basePos = map.ProvinceCentre(w.Location);
                if (!map.InWorldView(view,basePos)) continue;
                var col = ColourOf(w.Owner);

                float seed = Seed(w.Id);
                var plane = Piece("air/" + w.Role, now, flying ? UnitModels.Pose.Moving : UnitModels.Pose.Idle);
                if (!flying)
                {
                    // Try nearby slots in stable order. Airfields have a leader back to their province.
                    var apron = basePos + new Vector2(-60, -20) / z;
                    float best = -1f;
                    foreach (var delta in ApronOffsets)
                    {
                        var candidate = basePos + delta / z;
                        if (labelSpace?.HasPoint(candidate)==true) continue;
                        float clear = 85f;
                        foreach (var p in occupied!) clear = Mathf.Min(clear, (p-candidate).Length()*z);
                        if (clear > best) { best=clear; apron=candidate; }
                        if (clear >= 76f) break;
                    }
                    occupied!.Add(apron);
                    if (w.Owner == me) _airTargets.Add((w.Id,apron));
                    DrawLine(basePos,apron,MapPalette.ArmiesBlue8S51,2.8f/z,true);
                    DrawLine(basePos,apron,MapPalette.ArmiesGold80,1.0f/z,true);
                    DrawSetTransform(apron, -0.35f, Vector2.One / z);
                    var landing = new Rect2(-26, -17, 52, 34);
                    DrawRect(landing.Grow(1.4f), MapPalette.ArmiesBlue7S53);
                    DrawRect(landing, MapPalette.ArmiesBlue22);
                    DrawRect(landing,col.Lerp(Colors.White,0.35f),false,1,true);
                    for (int lane=-1;lane<=1;lane+=2)
                        for (int j=-2;j<=2;j++)
                            DrawLine(new(lane*20,j*4),new(lane*24,j*4),MapPalette.ArmiesGold81,1.5f);
                    DrawLine(new(-22, 0), new(22, 0), MapPalette.ArmiesGrey75, 1f);
                    DrawSetTransform(apron + new Vector2(2, 2) / z, -0.58f, new Vector2(s, s));
                    UnitModels.Aircraft(this, w.Role, now, false, col, shadow: true, model: plane);
                    DrawSetTransform(apron, -0.58f, new Vector2(s, s));
                    UnitModels.Aircraft(this, w.Role, now, false, col, model: plane);
                    Chip(apron + new Vector2(0, 9) / z, w.Size, w.Strength, col, w.Id == SelectedWing, false, false,"air/"+w.Role,w.Owner,flying);
                    StackBadge(apron + new Vector2(0, -6) / z, parked[w.Location], new Vector2(20, -10));
                    continue;
                }
                var (radius, speed) = w.Role switch
                {
                    "bomber" => (44f, 0.45f), "transport" => (40f, 0.4f), "drone" => (22f, 0.35f), "cas" => (28f, 0.85f), _ => (34f, 1.05f)
                };
                radius *= unit * 1.13f;
                float dir = w.Id % 2 == 0 ? 1 : -1;
                var centre = basePos + new Vector2(k * 40, -40 - k * 16) / z;
                var lift = new Vector2(-7, -16) / z; // planes fly above their shadows
                {
                    // One representative aircraft per wing.
                    float a = dir * (now * speed + seed * Mathf.Tau);
                    float r = radius;
                    Vector2 At(float ang) => centre + new Vector2(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r * 0.62f) / z;
                    var p = At(a);
                    var tangent = new Vector2(-Mathf.Sin(a) * r, Mathf.Cos(a) * r * 0.62f) * dir;
                    float heading = tangent.Angle();
                    // shadow on the ground, then a fading contrail, then the plane
                    DrawSetTransform(p, heading, new Vector2(s, s));
                    UnitModels.Aircraft(this, w.Role, now, true, col, shadow: true, model: plane);
                    DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                    if (w.Role is "fighter" or "bomber")
                    {
                        var trail = new Vector2[10];
                        var colours = new Color[10];
                        for (int j = 0; j < 10; j++)
                        {
                            trail[j] = At(a - dir * j * 0.07f) + lift;
                            colours[j] = new Color(MapPalette.ArmiesWhite100, 0.45f * (1 - j / 10f));
                        }
                        DrawPolylineColors(trail, colours, 1.4f / z);
                    }
                    DrawSetTransform(p + lift, heading, new Vector2(s, s) * 1.12f);
                    UnitModels.Aircraft(this, w.Role, now, true, col, silhouette: outline, model: plane);
                    DrawSetTransform(p + lift, heading, new Vector2(s, s));
                    UnitModels.Aircraft(this, w.Role, now, true, col, model: plane);
                    {
                        if (w.Owner == me) _airTargets.Add((w.Id,p+lift));
                        DrawSetTransform(p + lift, 0, Vector2.One / z);
                        UnitModels.MissionEffect(this, w.Mission, Mathf.PosMod(now * 0.6f + seed, 1f), -lift * z);
                    }
                    DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                }
                if(w.Owner==me && !map.ModelsOnly)_airTargets.Add((w.Id,centre+new Vector2(radius+14,21)/z));
                Chip(centre + new Vector2(radius + 14, -4) / z, w.Size, w.Strength, col, w.Id == SelectedWing, false, false,"air/"+w.Role,w.Owner,flying);
            }
        }
    }
}
