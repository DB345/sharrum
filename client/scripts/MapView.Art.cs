using Godot;

namespace Meridian.Client;

public partial class MapView
{
    // Keep procedural colours for new states and countries outside the curated palette.
    internal Color PoliticalInk(int id)
    {
        string key = id <= _mapData.Countries.Count && _snap.Nation(id).Name == _mapData.Country(id).Name ? _mapData.Country(id).RealRef : "";
        return new Color(key switch
        {
            "USA" => "568bc2", "CAN" => "c86362", "MEX" => "469978",
            "BRA" => "75ae61", "ARG" => "75b5c9", "GBR" => "ad4560",
            "FRA" => "526fc0", "DEU" => "778397", "ITA" => "56a488",
            "ESP" => "ddac52", "POL" => "d4879c", "RUS" => "85a989",
            "TUR" => "c15e48", "IRN" => "55a7a4", "SAU" => "408467",
            "EGY" => "d19a65", "ZAF" => "ba9161", "NGA" => "589974",
            "IND" => "e39a48", "PAK" => "409588", "CHN" => "bd504e",
            "JPN" => "e1a2ae", "KOR" => "7684c8", "IDN" => "d07953",
            "AUS" => "d6b464", _ => _snap.Nation(id).Color
        });
    }

    // A geographic reference layer, independent of changing state borders.
    private static readonly (double Lon, double Lat)[] Cities =
    {
        (-74.01,40.71), (-118.24,34.05), (-87.63,41.88), (-122.42,37.77),
        (-95.37,29.76), (-79.38,43.65), (-73.57,45.5), (-123.12,49.28),
        (-103.35,20.67), (-46.63,-23.55), (-43.17,-22.91), (-75.57,6.25),
        (-58.38,-34.60), (-70.67,-33.45), (-77.04,-12.05), (-99.13,19.43),
        (-2.24,53.48), (2.17,41.39), (5.37,43.3), (9.19,45.46),
        (9.99,53.55), (11.58,48.14), (4.48,51.92), (30.32,59.94),
        (28.98,41.01), (82.92,55.03), (60.6,56.84), (30.48,50.45),
        (3.39,6.52), (28.05,-26.20), (18.42,-33.93), (-7.59,33.57),
        (29.92,31.2), (15.31,-4.32), (39.19,21.49), (55.27,25.2),
        (67.01,24.86), (72.88,19.08), (88.36,22.57), (77.59,12.97),
        (80.27,13.08), (90.41,23.81), (121.47,31.23), (113.26,23.13),
        (114.17,22.32), (104.07,30.57), (114.31,30.59), (106.55,29.56),
        (135.50,34.69), (136.91,35.18), (129.08,35.18), (106.63,10.82),
        (112.75,-7.25), (120.98,14.6), (151.21,-33.87), (144.96,-37.81),
        (115.86,-31.95), (174.76,-36.85)
    };

    private partial class Graticule(MapView map) : Node2D
    {
        public override void _Draw()
        {
            var g = map._geo;
            var tint = new Color("a4d6db20");
            for (int lon = -165; lon < 180; lon += 15)
            {
                float x = g.Project(lon, 0).X;
                DrawLine(new(x, 0), new(x, g.Height), tint);
            }
            for (int lat = -75; lat <= 75; lat += 15)
            {
                float y = g.Project(0, lat).Y;
                DrawLine(new(0, y), new(g.Width, y), lat == 0 ? new Color("c8e6ce44") : tint);
            }
        }
    }
}
