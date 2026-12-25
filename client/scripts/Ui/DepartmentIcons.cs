using Godot;

namespace Meridian.Client.Ui;

/// <summary>Small line icons for the fixed navigation bars. Each is rasterized once per control.</summary>
internal static class DepartmentIcons
{
    public static void Set(Button button, string department)
    {
        string path = department switch
        {
            "Cabinet" => "M2 7L10 2L18 7ZM4 9V15M10 9V15M16 9V15M2 18H18",
            "Budget" => "M3 4H17V16H3ZM3 8H17M7 8V16M10 12H14",
            "Trade" => "M2 6H18L14 2M18 14H2L6 18",
            "Tech" => "M7 2H13M8 2V8L3 16L4 18H16L17 16L12 8V2M6 12H14",
            "Energy" => "M12 1L3 11H9L8 19L17 8H11Z",
            "Politics" => "M3 16V12Q10 4 17 12V16M1 18H19M10 8V2L15 4L10 6M7 16V13M13 16V13",
            "Diplomacy" => "M2 10A8 8 0 1 0 18 10A8 8 0 1 0 2 10M2 10H18M10 2Q2 10 10 18Q18 10 10 2",
            "Army" => "M3 3L10 2L17 3V9Q17 14 10 18Q3 14 3 9ZM6 10L10 6L14 10",
            "Ledger" => "M3 3V17H18M7 13V10M11 13V4M15 13V7",
            "Factories" => "M2 17V8L8 5V9L13 6V11L15 2H17L18 17ZM5 14H7M10 14H12",
            "Readiness" => "M2 15A8 8 0 1 1 18 15M10 12L15 6M5 16H15",
            "Treasury" => "M2 5H18V15H2ZM7 10A3 3 0 1 0 13 10A3 3 0 1 0 7 10",
            "Corporations" => "M3 18V7H9V18M9 18V2H17V18M12 6H14M12 10H14M1 18H19",
            "Intelligence" => "M1 10Q10 -2 19 10Q10 22 1 10ZM7 10A3 3 0 1 0 13 10A3 3 0 1 0 7 10",
            "Find" => "M2 8A6 6 0 1 0 14 8A6 6 0 1 0 2 8M13 13L18 18",
            _ => ""
        };
        Paint(button, path, UiTheme.Gold);
    }

    public static void MapIcon(Button button, MapMode mode)
    {
        string path = mode switch
        {
            MapMode.Political => "M4 18V2M4 3Q8 1 11 3T17 3V11Q14 13 11 11T4 11",
            MapMode.Terrain => "M1 17L7 5L14 17ZM10 10L14 4L19 17H14M5 10L7 11L9 10",
            MapMode.Climate => "M3 7A4 4 0 1 1 11 8M7 1V2M2 3L3 4M1 8H2M6 17A3 3 0 0 1 6 11A5 5 0 0 1 16 12A2.5 2.5 0 0 1 16 17Z",
            MapMode.Risk => "M10 2L19 17H1ZM10 7V11M10 14V14.4",
            MapMode.Elevation => "M3 16H17M4 12H16M5 8H15M7 5L10 2L13 5",
            MapMode.Regions => "M2 4L7 2L13 4L18 2V16L13 18L7 16L2 18ZM7 2V16M13 4V18",
            MapMode.Continents => "M2 10A8 8 0 1 0 18 10A8 8 0 1 0 2 10M3 7L8 9L10 14L8 17M14 4L11 8L16 11L18 9",
            MapMode.Economy => "M2 2V17H18M5 13L9 8L12 10L18 4M13 4H18V9",
            MapMode.Development => "M2 17V13H5V17ZM8 17V8H11V17ZM14 17V3H17V17Z",
            MapMode.Population => "M6 7A4 4 0 1 0 14 7A4 4 0 1 0 6 7M3 17Q10 7 17 17ZM2 5V9M18 5V9",
            MapMode.Resources => "M2 7L6 3H14L18 7L10 17ZM2 7H18M6 3L10 17L14 3",
            MapMode.Technology => "M5 5H15V15H5ZM8 8H12V12H8ZM8 2V5M12 2V5M8 15V18M12 15V18M2 8H5M2 12H5M15 8H18M15 12H18",
            MapMode.Power => "M12 1L3 11H9L8 19L17 8H11Z",
            MapMode.Government => "M2 7L10 2L18 7ZM4 9V15M10 9V15M16 9V15M2 18H18",
            MapMode.Separatism => "M7 2H3V18H7M13 2H17V18H13M11 2L8 9L12 11L9 18",
            MapMode.Opinion => "M2 3H18V14H9L5 18V14H2ZM6 8H14",
            MapMode.Relations => "M8 12L12 8M7 8L4 11A4 4 0 0 0 10 17L13 14M13 12L16 9A4 4 0 0 0 10 3L7 6",
            MapMode.Blocs => "M8 2H12V6H8ZM2 14H6V18H2ZM14 14H18V18H14ZM10 6V10M4 14V10H16V14",
            MapMode.Supply => "M2 6L10 2L18 6V14L10 18L2 14ZM2 6L10 10L18 6M10 10V18",
            MapMode.Air => "M10 2L12 8L18 11V13L12 12L11 16L13 18H7L9 16L8 12L2 13V11L8 8Z",
            MapMode.Corporate => "M3 18V7H9V18M9 18V2H17V18M12 6H14M12 10H14M1 18H19",
            MapMode.Deterrence => "M3 3L10 2L17 3V9Q17 14 10 18Q3 14 3 9ZM7 9H13M10 6V12",
            MapMode.Intelligence => "M1 10Q10 -2 19 10Q10 22 1 10ZM7 10A3 3 0 1 0 13 10A3 3 0 1 0 7 10",
            _ => ""
        };
        Paint(button, path, UiTheme.Text);
        button.AddThemeColorOverride("icon_pressed_color", UiTheme.Gold);
        button.AddThemeColorOverride("icon_hover_pressed_color", UiTheme.Gold);
    }

    private static void Paint(Button button, string path, Color colour)
    {
        if (path.Length == 0) return;
        using var raster = new Image();
        var svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='17' height='17' viewBox='0 0 20 20'><path d='{path}' fill='none' stroke='#{colour.ToHtml(false)}' stroke-width='1.6' stroke-linejoin='round' stroke-linecap='round'/></svg>";
        if(raster.LoadSvgFromString(svg,2)==Error.Ok)
        {
            raster.Resize(17,17,Image.Interpolation.Lanczos);
            button.Icon=ImageTexture.CreateFromImage(raster);
        }
    }
}
