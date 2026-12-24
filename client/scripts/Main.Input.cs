using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Meridian.Client.Ui;
using Meridian.Sim;
using Meridian.Sim.Commands;
using Meridian.Sim.Corporations;
using Meridian.Sim.Content;
using Meridian.Sim.Economy;
using Meridian.Sim.Map;
using Meridian.Sim.Military;
using Meridian.Sim.Presentation;
using Meridian.Sim.Runtime;

namespace Meridian.Client;

/// <summary>Keyboard and mouse.</summary>
public partial class Main
{
    // Mouse motion reaches _UnhandledInput only when no UI control took it, so this tracks "over the map".
    public override void _Input(InputEvent e)
    {
        if (_benchmark)
        {
            if (_benchDone && e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F11 }) OS.ShellOpen(ProjectSettings.GlobalizePath("user://benchmarks"));
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) CloseClient();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_titleOpen && !_busy && e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F11 })
        {
            GetViewport().SetInputAsHandled();
            _benchRequested = true;
            Callable.From(() => { if (GetTree().ReloadCurrentScene() != Error.Ok) _benchRequested = false; }).CallDeferred();
            return;
        }
        if (e is InputEventMouseMotion) _mouseOverMap = false;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_runner is null || _busy || _titleOpen) return;
        if(e is InputEventKey {Pressed:true,Echo:false,CtrlPressed:true,Keycode:Key.K})
        {
            _directory.PopupCentered();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_veil.Visible)
        {
            if (e is InputEventKey {Pressed:true,Echo:false} deskKey)
            {
                if(deskKey.Keycode==Key.F2 && _tab!="World") WorldPage("Supply");
                else if(deskKey.Keycode==Key.F4 && _tab=="World")OpenDesk(_snap?.Cabinet?.Pending!=null?"Decisions":"Briefing");
                else if (deskKey.Keycode is Key.Escape or Key.F4 or Key.F2) CloseDesk();
                else if (deskKey.Keycode==Key.Space) ToggleClock();
            }
            GetViewport().SetInputAsHandled();
            return;
        }
        switch (e)
        {
            case InputEventKey { Pressed: true, Echo: false } key:
                if (_link != null && key.Keycode is >= Key.Key1 and <= Key.Key5 or Key.Equal or Key.KpAdd or Key.Minus or Key.KpSubtract) return;
                switch (key.Keycode)
                {
                    case Key.F2: WorldPage("Supply"); break;
                    case Key.F4: OpenDesk(_snap?.Cabinet?.Pending!=null?"Decisions":"Briefing"); break;
                    case Key.F7:
                        _map.SetWeather(!_map.ShowWeather);
                        if (_selected > 0) RefreshProvincePanel();
                        if (_inspectArmy && _snap != null) InspectFormation(_snap);
                        break;
                    case Key.F6: _map.CycleNight(); if (_selected > 0) RefreshProvincePanel(); break;
                    case Key.F3: _perf.Visible = !_perf.Visible; _perfChoice.Select(_perf.Visible ? 1 : 0); break;
                    case Key.F10: OpenMenu(); break;
                    case Key.F9: NetworkMenu(); break;
                    case Key.Space: ToggleClock(); break;
                    case >= Key.Key1 and <= Key.Key5: _runner.Speed = (int)(key.Keycode - Key.Key1) + 1; break;
                    case Key.Equal or Key.KpAdd: _runner.Speed++; break;
                    case Key.Minus or Key.KpSubtract: _runner.Speed--; break;
                    case Key.Q: SetMapMode(MapMode.Political); break;
                    case Key.E: SetMapMode(MapMode.Terrain); break;
                    case Key.R: SetMapMode(_map.Mode == MapMode.Climate ? MapMode.Risk : MapMode.Climate); break;
                    case Key.T: SetMapMode(MapMode.Elevation); break;
                    case Key.G: ToggleMilitary(); break;
                    case Key.C: SetMapMode(_map.Mode == MapMode.Regions ? MapMode.Continents : MapMode.Regions); break;
                    case Key.Period: SetMapMode(MapMode.Supply); break;
                    case Key.Comma: SetMapMode(MapMode.Air); break;
                    case Key.Y: SetMapMode(MapMode.Economy); break;
                    case Key.U: SetMapMode(MapMode.Development); break;
                    case Key.P: SetMapMode(MapMode.Population); break;
                    case Key.O: SetMapMode(MapMode.Resources); break;
                    case Key.J: SetMapMode(MapMode.Technology); break;
                    case Key.V: SetMapMode(MapMode.Power); break;
                    case Key.N: ToggleEnergy(); break;
                    case Key.Semicolon: ToggleCorporations(); break;
                    case Key.Slash: SetMapMode(MapMode.Corporate); break;
                    case Key.Apostrophe: SetMapMode(MapMode.Deterrence); break;
                    case Key.Backslash: SetMapMode(MapMode.Intelligence); break;
                    case Key.I: TogglePolitics(); break;
                    case Key.H: ToggleDiplomacy(); break;
                    case Key.Z: CycleDiplomaticMode(); break;
                    case Key.M: SetMapMode(MapMode.Government); break;
                    case Key.B: SetMapMode(MapMode.Separatism); break;
                    case Key.X: ToggleTrade(); break;
                    case Key.K: ToggleTech(); break;
                    case Key.F: ToggleBudget(); break;
                    case Key.L: ToggleLedger(); break;
                    case Key.F8 when _link == null:
                        _ai.Visible = !_ai.Visible;
                        if (_ai.Visible) Raise(_ai);
                        if (_ai.Visible && _snap != null) _ai.Update(_snap, _selected > 0 ? _snap.ProvinceOwner[_selected - 1] : 0);
                        break;
                    case Key.Escape:
                        if (_ai.Visible) _ai.Hide();
                        else if (_military.Visible) ToggleMilitary();
                        else if (_army != 0) SelectArmy(0);
                        else if (_fleet != 0) SelectFleet(0);
                        else if (_diplomacy.Visible) ToggleDiplomacy();
                        else if (_politics.Visible) TogglePolitics();
                        else if (_corporations.Visible) ToggleCorporations();
                        else if (_energy.Visible) ToggleEnergy();
                        else if (_tech.Visible) ToggleTech();
                        else if (_trade.Visible) ToggleTrade();
                        else if (_budget.Visible) ToggleBudget();
                        else if (_ledger.Visible) ToggleLedger();
                        else SelectProvince(0);
                        break;
                    default: return;
                }
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton mb when mb.Pressed && (mb.ButtonIndex == MouseButton.WheelUp || mb.ButtonIndex == MouseButton.WheelDown):
            {
                WheelZoom(mb, mb.Position - GetViewportRect().GetCenter());
                break;
            }
            case InputEventMouseButton mb when mb.ButtonIndex is MouseButton.Right or MouseButton.Middle:
                _dragging = mb.Pressed;
                if (mb.Pressed) _dragDistance = 0;
                // a right click without a drag moves the selected army (overseas too) or sails the selected fleet
                else if (mb.ButtonIndex == MouseButton.Right && _dragDistance < DragThreshold && _army != 0 && _snap?.PlayerNation is > 0 and var me)
                {
                    int to = _map.ProvinceAt(MapMouse());
                    if (_previewRevision == (_link?.Status?.Revision ?? -1) && _moveKey == (me, _army, 0, to, _snap.Date.DayNumber) && _moveCheck is { IsCompletedSuccessfully: true, Result.Blocked: not null }) break;
                    _moveKey = default;
                    if (to > 0) Issue(new MoveArmyCommand { Nation = me, Army = _army, Province = to });
                }
                else if (mb.ButtonIndex == MouseButton.Right && _dragDistance < DragThreshold && _fleet != 0 && _snap?.PlayerNation is > 0 and var me2)
                {
                    int zone = _map.SeaZoneAt(MapMouse());
                    if (_previewRevision == (_link?.Status?.Revision ?? -1) && _moveKey == (me2, 0, _fleet, zone, _snap.Date.DayNumber) && _moveCheck is { IsCompletedSuccessfully: true, Result.Blocked: not null }) break;
                    _moveKey = default;
                    if (zone > 0) Issue(new MoveFleetCommand { Nation = me2, Fleet = _fleet, Zone = zone });
                }
                else if (mb.ButtonIndex == MouseButton.Right && _dragDistance < DragThreshold && _wing != 0)
                {
                    int prov = _map.ProvinceAt(MapMouse());
                    if (prov > 0) { if (!_military.Visible) ToggleMilitary(); _military.SetAirTarget(prov); }
                }
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } left:
            {
                // Left button: hold and move to pan the map; a press and release without moving is a click.
                if (left.Pressed)
                {
                    _leftDown = true;
                    _dragging = true;
                    _dragDistance = 0;
                    break;
                }
                if (!_leftDown) break;
                _leftDown = false;
                _dragging = false;
                Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
                if (_dragDistance >= DragThreshold) break;
                int combatTile = _map.ProvinceAt(MapMouse());
                if (_snap?.PlayerNation>0 && _map.Contacts?.Battles.FirstOrDefault(b=>b.Province==combatTile) is {} combat)
                { EnterField(combat.BattleId);break; }
                // A nested stack opens on the first click; the next click picks a unit from it. Any other click folds it.
                if (_map.ExpandStackAt(MapMouse())) break;
                int army = _snap is { PlayerNation: > 0 } ? _map.ArmyAt(MapMouse(), _snap.PlayerNation) : 0;
                int fleet = army == 0 && _snap is { PlayerNation: > 0 } ? _map.FleetAt(MapMouse(), _snap.PlayerNation) : 0;
                _map.CollapseStacks(); // Pick using the positions that were drawn.
                if (army!=0 && _map.Contacts?.Battles.FirstOrDefault(x=>x.AttackLine?.Armies.Contains(army)==true || x.DefenseLine?.Armies.Contains(army)==true) is {} clash)
                    EnterField(clash.BattleId);
                else if (army != 0) SelectArmy(army, inspect: true);
                else if (fleet != 0) SelectFleet(fleet);
                else if (_map.WingAt(MapMouse()) is > 0 and var wing)
                {
                    if (!_military.Visible) ToggleMilitary();
                    _military.SelectWing(wing);
                    SelectWing(wing);
                }
                else SelectProvince(_map.ProvinceAt(MapMouse()));
                break;
            }
            case InputEventMouseMotion motion:
                _mouseOverMap = true;
                if (_dragging)
                {
                    _dragDistance += motion.Relative.Length();
                    // Small jitters during a click don't nudge the map; once past the threshold the map follows the cursor.
                    if (!_leftDown || _dragDistance >= DragThreshold)
                        _camera.Position -= motion.Relative / _camera.Zoom.X;
                    if (_leftDown) Input.SetDefaultCursorShape(_dragDistance >= DragThreshold ? Input.CursorShape.Drag : Input.CursorShape.Arrow);
                }
                break;
        }
    }
}
