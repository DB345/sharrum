using System.Linq;
using Godot;
using Meridian.Client.Ui;

namespace Meridian.Client;

public partial class Main
{
    // Explanations that mention specific standard swatches must follow the option.
    private string ModeHint(MapMode mode, string standard)
    {
        if (!_map.AccessibleColours) return standard;
        return mode switch
        {
            MapMode.Power => "\nElectricity price against each nation's 1999 price. Dark blue is cheaper, gold dearer. Blackouts have a separate swatch.",
            MapMode.Separatism => "\nSupport for independence. The legend marks open rebellion separately.",
            MapMode.Air => "\nOrange favours the enemy, blue our forces. Patrols and bomb damage have separate swatches.",
            MapMode.Relations => "\nOur alliances, rivalries, guarantees, blocs and pacts. See the key. Darker areas are unrecognised or sanctioned.",
            MapMode.Opinion => "\nOrange is hostile and blue friendly. Press Z again for relations.",
            MapMode.Corporate => "\nLeading corporation by sector. Brighter means more influence. Hover for capture or client status. Open corporations with ;.",
            _ => standard
        };
    }

    private void UpdateLegend()
    {
        if (_legend == null) return;
        Wipe(_legendRow);
        var mode = _map.Mode;
        var row = Row(_legendRow, 7);
        void Line() => row = Row(_legendRow, 7);
        void Note(string text, bool heading = false)
        {
            var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
            if (heading) UiTheme.Title(label);
            else UiTheme.Caption(label);
            label.AddThemeFontSizeOverride("font_size", 13);
            row.AddChild(label);
        }
        void Chip(Color ink, string name)
        {
            row.AddChild(new ColorRect { Color = ink, MouseFilter = Control.MouseFilterEnum.Ignore,
                CustomMinimumSize = new(12, 12), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
            Note(name);
        }
        void Scale(string key, string low, string high)
        {
            Note(low);
            for (int i = 0; i <= 6; i++)
                row.AddChild(new ColorRect { Color = _map.Gradient("client." + key + "_colors", i / 6.0),
                    CustomMinimumSize = new(15, 9), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                    MouseFilter = Control.MouseFilterEnum.Ignore });
            Note(high);
        }
        void Ranged(string key, string unit, string format = "N0")
        {
            var range = _defs.GetDoubleList($"client.{key}_range");
            Scale(key, range[0].ToString(format), range[1].ToString(format) + " " + unit + " · log");
        }
        void Categories(string group, params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                if (i % 4 == 0) Line();
                Chip(_map.Category(_map.DefColor($"client.{group}_colors.{names[i].ToLowerInvariant()}")), names[i]);
            }
        }
        Note($"{mode}   /   {ModeKeys.First(x => x.Mode == mode).Key}", true);
        if (_map.AccessibleColours) Note("·  Colour-blind");
        switch (mode)
        {
            case MapMode.Political: Note("National borders  ·  Stripes = occupation  ·  Haze = limited sight"); break;
            case MapMode.Terrain: Note("Relief and land cover  ·  F7 weather"); Categories("terrain", "Plains","Forest","Jungle","Hills","Mountains","Desert","Tundra","Marsh","Urban"); break;
            case MapMode.Climate: Categories("climate","Tropical","Arid","Subtropical","Temperate","Boreal","Polar"); break;
            case MapMode.Risk:
                Note("Current hazards and exposure");
                Line();
                Chip(_map.Category(MapPalette.Hurricane),"Hurricane"); Chip(_map.Category(MapPalette.Storm),"Storm");
                Chip(_map.Category(MapPalette.FlashFlood),"Flash flood"); Chip(_map.Category(MapPalette.DrySpell),"Dry spell");
                Line();
                Chip(_map.Category(MapPalette.Flooded),"Flooded"); Chip(_map.Category(MapPalette.SeaWall),"Walls");
                Chip(_map.Category(MapPalette.CoastalRisk),"Coast"); Chip(_map.Category(MapPalette.Drought),"Drought");
                Chip(_map.Category(MapPalette.Heat),"Heat"); break;
            case MapMode.Elevation: Categories("elevation","Lowland","Upland","Highland"); break;
            case MapMode.Regions: Note("Shared fill = one region  ·  Hover for region and continent"); break;
            case MapMode.Continents: Note("Shared fill = one continent  ·  Hover for its name"); break;
            case MapMode.Economy: Ranged("economy","USD per person"); break;
            case MapMode.Development: Ranged("development","mean development"); break;
            case MapMode.Population: Ranged("population","people/km²"); break;
            case MapMode.Resources: Line(); Note(_map.ResourceLegend); break;
            case MapMode.Technology: Scale("technology","No discoveries","World leader"); break;
            case MapMode.Power: Ranged("power","of 1999","P0"); Chip(_map.ExceptionInk("power_blackout"),"Blackout"); break;
            case MapMode.Government:
                Note("Form of government");
                if (_snap?.PoliticsWorld is {} politics)
                {
                    int i = 0;
                    foreach (var g in politics.Governments)
                    {
                        if (i++ % 3 == 0) Line();
                        Chip(_map.Category(new Color(g.Color)), g.Name);
                    }
                }
                break;
            case MapMode.Separatism: Scale("separatism","Low","Threshold"); Chip(_map.ExceptionInk("separatism_rebellion"),"Open rebellion"); break;
            case MapMode.Opinion: Scale("opinion","−200 hostile","+200 friendly"); Note("·  How they see us"); break;
            case MapMode.Relations:
                Note("Darker = sanctioned or unrecognised");
                string[] labels = { "Neutral","Ally","Rival","Rivals us","Guarantee","Bloc","Pact","Home" };
                for (int i = 0; i < labels.Length; i++)
                {
                    if (i % 4 == 0) Line();
                    Chip(_map.RelationInk(i), labels[i]);
                }
                break;
            case MapMode.Blocs:
                Note(_map.BlocKindName + "  ·  Press again to cycle");
                string kind = _map.BlocKind switch { 0 => "alliance", 1 => "economic", _ => "regional" };
                if (_snap?.DiplomacyWorld is {} diplomacy)
                    foreach (var b in diplomacy.Blocs.Where(b => b.Kind == kind).OrderByDescending(b=>b.Members.Length).Take(8))
                    {
                        Line();
                        Chip(_map.Category(new Color(b.Color)), $"{b.Name} ({b.Members.Length})");
                    }
                break;
            case MapMode.Supply: Ranged("supply","units before attrition"); break;
            case MapMode.Air:
                Scale("air","Enemy","Friendly"); Line();
                Chip(_map.DefColor("client.air_none_color"),"Quiet");
                Chip(_map.DefColor("client.air_presence_color"),"Patrolled");
                Chip(_map.DefColor("client.bomb_color"),"Bomb damage tint"); break;
            case MapMode.Corporate:
                Note("Sector of leading firm  ·  Brighter = more influence"); Line();
                Chip(_map.Category(_map.DefColor("client.corporate_capture_color")),"Capture tint");
                Chip(_map.Category(_map.DefColor("client.corporate_client_color")),"Client state tint"); break;
            case MapMode.Deterrence: Note("Ring + program  ·  Disc I  ·  Diamond II  ·  Trefoil III  ·  Triangle = gap"); break;
            case MapMode.Intelligence:
                Note("Thread = building  ·  Eye = ready  ·  Fist = movement"); Line();
                Chip(MapPalette.IntelOchre52,"Claim"); Chip(MapPalette.IntelRed48,"Exposed");
                Chip(MapPalette.IntelViolet50,"Disrupted command"); break;
        }
        foreach (Control line in _legendRow.GetChildren()) line.MouseFilter = Control.MouseFilterEnum.Ignore;
        _legend.ResetSize();
        _legend.Position = new(12, GetViewportRect().Size.Y - 92 - _legend.GetCombinedMinimumSize().Y);
    }
}
