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
        if (path.Length == 0) return;
        using var raster = new Image();
        var svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='17' height='17' viewBox='0 0 20 20'><path d='{path}' fill='none' stroke='#ecc585' stroke-width='1.6' stroke-linejoin='round' stroke-linecap='round'/></svg>";
        if(raster.LoadSvgFromString(svg,2)==Error.Ok)
        {
            raster.Resize(17,17,Image.Interpolation.Lanczos);
            button.Icon=ImageTexture.CreateFromImage(raster);
        }
    }
}
