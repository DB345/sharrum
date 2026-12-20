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
            "AFG" => "9f7c67", "AGO" => "aa5248", "ALB" => "d0362f", "AND" => "6091ad",
            "ARE" => "629c7f", "ARG" => "79bfdf", "ARM" => "d08359", "ATG" => "e38b63",
            "AUS" => "d8ae50", "AUT" => "ee8390", "AZE" => "4bc9d7", "BDI" => "d76156",
            "BEL" => "ecc34e", "BEN" => "218a8a", "BFA" => "aa6455", "BGD" => "319687",
            "BGR" => "60ab80", "BHR" => "b94957", "BHS" => "41c2c5", "BIH" => "3971ad",
            "BLR" => "677c36", "BLZ" => "527ab2", "BOL" => "d0984b", "BRA" => "419a55",
            "BRB" => "466ab4", "BRN" => "e4c353", "BTN" => "fac92f", "BWA" => "79bfe0",
            "CAF" => "679f52", "CAN" => "d45956", "CHE" => "b6333e", "CHL" => "465ead",
            "CHN" => "c84339", "CIV" => "e88a44", "CMR" => "218a91", "COD" => "4483c2",
            "COG" => "d0ad44", "COL" => "e5bd48", "COM" => "49a382", "CPV" => "496fbb",
            "CRI" => "4596bd", "CUB" => "5c8dc6", "CYP" => "e9b272", "CZE" => "5085b1",
            "DEU" => "505966", "DJI" => "6ebcbb", "DMA" => "468958", "DNK" => "b73d53",
            "DOM" => "c35c66", "DZA" => "529c7d", "ECU" => "d08a21", "EGY" => "e5a659",
            "ERI" => "985244", "ESP" => "e0a138", "EST" => "599fde", "ETH" => "599859",
            "FIN" => "b3d5e4", "FJI" => "5facc6", "FRA" => "366bc3", "FSM" => "8dcae6",
            "GAB" => "6dad71", "GBR" => "af3547", "GEO" => "e7b7ad", "GHA" => "d7c252",
            "GIN" => "bb5354", "GMB" => "4ba1bb", "GNB" => "dca656", "GNQ" => "b44b51",
            "GRC" => "4b98d6", "GRD" => "d35f52", "GTM" => "70b5d6", "GUY" => "98b64e",
            "HND" => "4574bb", "HRV" => "de6767", "HTI" => "415b9d", "HUN" => "628e6c",
            "IDN" => "e56759", "IND" => "e8973f", "IRL" => "34a167", "IRN" => "36968e",
            "IRQ" => "d09f60", "ISL" => "4875aa", "ISR" => "699cd7", "ITA" => "30995b",
            "JAM" => "53a460", "JOR" => "b96e56", "JPN" => "e6959d", "KAZ" => "2fd0fa",
            "KEN" => "a64b3d", "KGZ" => "95214c", "KHM" => "4974be", "KIR" => "d65747",
            "KNA" => "3c8661", "KOR" => "5488c5", "KWT" => "599f7c", "LAO" => "c27c8a",
            "LBN" => "61a074", "LBR" => "536ca5", "LBY" => "83c26e", "LCA" => "62bbd8",
            "LIE" => "4766ac", "LKA" => "a35450", "LSO" => "508db5", "LTU" => "d5b44c",
            "LUX" => "83c3de", "LVA" => "a74b61", "MAR" => "b94448", "MCO" => "e96f70",
            "MDA" => "8a599f", "MDG" => "60a368", "MDV" => "48b693", "MEX" => "298962",
            "MHL" => "5e93c2", "MKD" => "dc923b", "MLI" => "83c26e", "MLT" => "c45557",
            "MMR" => "989136", "MNG" => "587fbc", "MOZ" => "b59052", "MRT" => "366e59",
            "MUS" => "5a8db5", "MWI" => "a54f5e", "MYS" => "4e6fa4", "NAM" => "5578a2",
            "NER" => "e1a269", "NGA" => "216036", "NIC" => "8abbd7", "NLD" => "eb823a",
            "NOR" => "b34c5c", "NPL" => "982859", "NRU" => "4974bd", "NZL" => "3c6497",
            "OMN" => "de6744", "PAK" => "286c52", "PAN" => "cf5b64", "PER" => "c85751",
            "PHL" => "4775c2", "PLW" => "6ab8ca", "PNG" => "a4564e", "POL" => "da819f",
            "PRK" => "8a3644", "PRT" => "205990", "PRY" => "686daf", "PSX" => "50875d",
            "QAT" => "97415d", "ROU" => "e4bd4e", "RUS" => "839f87", "RWA" => "5eafba",
            "SAU" => "327652", "SDN" => "b48050", "SEN" => "549750", "SGP" => "ce4d58",
            "SLB" => "608f67", "SLE" => "50ab90", "SLV" => "3d449f", "SMR" => "7fbfdd",
            "SOM" => "679ff3", "SRB" => "996078", "STP" => "4e9463", "SUR" => "c45856",
            "SVK" => "83adc9", "SVN" => "73b7b1", "SWE" => "3979b4", "SWZ" => "a85865",
            "SYC" => "4a9bb4", "SYR" => "835260", "TCD" => "535f9d", "TGO" => "759b48",
            "THA" => "673d8a", "TJK" => "e59859", "TKM" => "3d6e4b", "TLS" => "d6ad56",
            "TON" => "c55552", "TTO" => "ba4248", "TUN" => "c95762", "TUR" => "c84642",
            "TUV" => "63add7", "TWN" => "646fb7", "TZA" => "6edec9", "UGA" => "d7ad52",
            "UKR" => "4a82cd", "URY" => "507ca7", "USA" => "426ca4", "UZB" => "80aea4",
            "VAT" => "eedb7a", "VCT" => "55939f", "VEN" => "aa7637", "VNM" => "8f2939",
            "VUT" => "6f9854", "WSM" => "bb5158", "YEM" => "a75164", "ZAF" => "4b9867",
            "ZMB" => "529152", "ZWE" => "bbc260",
            _ => _snap.Nation(id).Color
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
            var tint = new Color("a4d6db0b");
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
