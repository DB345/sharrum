using Godot;

namespace Meridian.Client;

public partial class MapView
{
    // Keep procedural colours for new states and countries outside the curated palette.
    internal Color PoliticalInk(int id)
    {
        string key = id <= _mapData.Countries.Count && _snap.Nation(id).Name == _mapData.Country(id).Name ? _mapData.Country(id).RealRef : "";
        return MapPalette.Country(key, _snap.Nation(id).Color);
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
            var tint = MapPalette.ArtIce75;
            for (int lon = -165; lon < 180; lon += 15)
            {
                float x = g.Project(lon, 0).X;
                DrawLine(new(x, 0), new(x, g.Height), tint);
            }
            for (int lat = -75; lat <= 75; lat += 15)
            {
                float y = g.Project(0, lat).Y;
                DrawLine(new(0, y), new(g.Width, y), lat == 0 ? MapPalette.ArtJade84 : tint);
            }
        }
    }
}


/// <summary>Fixed cartographic, annotation and marker inks. Simulation colours
/// (new nations, sectors, terrain and goods) remain data-driven.</summary>
internal static class MapPalette
{
    internal static Color Deterrence(Ui.DeterrenceMark m) => new(m switch
    {
        Ui.DeterrenceMark.Program => "8fb6c9",
        Ui.DeterrenceMark.Minimal => "e2c35a",
        Ui.DeterrenceMark.Regional => "e88a3c",
        Ui.DeterrenceMark.Strategic => "d2453f",
        Ui.DeterrenceMark.Gap => "b05bd6",
        _ => "46525a",
    });

    internal static readonly Color[] Sequential = { new("182853"), new("226296"), new("4ca5b1"), new("fbe18c") };
    internal static readonly Color[] Diverging = { new("ad4710"), new("f1a653"), new("f6edcf"), new("7dbcdf"), new("225098") };
    internal static readonly Color[] Relations = { new("797a82"), new("2a84ce"), new("c54a05"), new("ffa83f"),
        new("78e6f0"), new("ae7acb"), new("dbb8a4"), new("fbec60") };
    internal static readonly Color Extreme = new("c44387");

    // Redistribute red/green contrast to blue and lightness at mesh rebuild time.
    internal static Color Accessible(Color ink)
    {
        float d = ink.R - ink.G;
        return new Color(Mathf.Clamp(ink.R + .16f*d, 0, 1), Mathf.Clamp(ink.G + .35f*d, 0, 1),
            Mathf.Clamp(ink.B - .72f*d, 0, 1), ink.A);
    }

    internal static readonly Color Tile = new("ba6751"), Sandstone = new("d4ab7d"), Slate = new("738296");
    internal static readonly Color FreightCab = new("d9c691"), FreightCar = new("948274");
    internal static Color Flame(float heat) => new(1f, 0.5f + 0.4f * heat, 0.15f, 0.95f * heat);
    internal static Color Exhaust(float r) => new(1f, 0.6f + 0.3f * (1 - r), 0.25f, 0.8f * (1 - r));

    internal static Color Country(string key, string fallback)
    {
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
            _ => fallback
        });
    }

    internal static readonly Color ArmiesBlue10 = new("091728f2");
    internal static readonly Color ArmiesBlue10S69 = new("08192bf4");
    internal static readonly Color ArmiesBlue13 = new("16212a");
    internal static readonly Color ArmiesBlue22 = new("273947ec");
    internal static readonly Color ArmiesBlue27 = new("394251");
    internal static readonly Color ArmiesBlue28 = new("354859");
    internal static readonly Color ArmiesBlue39 = new("526577");
    internal static readonly Color ArmiesBlue4 = new("020914ba");
    internal static readonly Color ArmiesBlue6 = new("04101a80");
    internal static readonly Color ArmiesBlue7 = new("09131d");
    internal static readonly Color ArmiesBlue72 = new("71bcff");
    internal static readonly Color ArmiesBlue7S53 = new("08121acb");
    internal static readonly Color ArmiesBlue8 = new("081422b0");
    internal static readonly Color ArmiesBlue8Alpha85 = new(0.06f, 0.08f, 0.1f, 0.85f);
    internal static readonly Color ArmiesBlue8S51 = new("0a141fb6");
    internal static readonly Color ArmiesBlue8S62 = new("081322");
    internal static readonly Color ArmiesBlue9 = new("081728f8");
    internal static readonly Color ArmiesCyan61 = new("66d3b7");
    internal static readonly Color ArmiesCyan67 = new("78ddbe");
    internal static readonly Color ArmiesCyan74 = new("8debd1");
    internal static readonly Color ArmiesGold60 = new("d8b45a");
    internal static readonly Color ArmiesGold72 = new("ffce71");
    internal static readonly Color ArmiesGold78 = new("e9d9a6");
    internal static readonly Color ArmiesGold80 = new("dbd7beac");
    internal static readonly Color ArmiesGold81 = new("ecdbb391");
    internal static readonly Color ArmiesGold82 = new("ffe1a1");
    internal static readonly Color ArmiesGold87 = new("f5e8c7");
    internal static readonly Color ArmiesGold88 = new("f4e8ce");
    internal static readonly Color ArmiesGold91 = new("f2eee0");
    internal static readonly Color ArmiesGrey125 = new(1.16f, 1.2f, 1.35f);
    internal static readonly Color ArmiesGrey17 = new("2a2c2e");
    internal static readonly Color ArmiesGrey66 = new("a0a8b3");
    internal static readonly Color ArmiesGrey7 = new("111214ee");
    internal static readonly Color ArmiesGrey75 = new("c3c6ba65");
    internal static readonly Color ArmiesNavy7 = new("090d19a8");
    internal static readonly Color ArmiesNavy81 = new("c3ccdc");
    internal static readonly Color ArmiesNavy9 = new("0b1425");
    internal static readonly Color ArmiesNavy9S54 = new("0b1425cc");
    internal static readonly Color ArmiesOchre73 = new("ffae75");
    internal static readonly Color ArmiesOchre75 = new("ffce80");
    internal static readonly Color ArmiesOrange67 = new("ff8257");
    internal static readonly Color ArmiesOrange67S100 = new("ff7758");
    internal static readonly Color ArmiesOrange68 = new("f78864");
    internal static readonly Color ArmiesOrange71 = new("ff926b");
    internal static readonly Color ArmiesRed55Alpha35 = new(1f, 0.15f, 0.1f, 0.35f);
    internal static readonly Color ArmiesTeal65 = new("72dbad");
    internal static readonly Color ArmiesWhite100 = new(1, 1, 1);
    internal static readonly Color ArtIce75 = new("a4d6db0b");
    internal static readonly Color ArtJade84 = new("c8e6ce44");
    internal static readonly Color BordersBlue15 = new("17253670");
    internal static readonly Color BordersBlue8 = new("081420f5");
    internal static readonly Color BordersBlue9 = new("091926cf");
    internal static readonly Color BordersGold83 = new("f0dbb6a4");
    internal static readonly Color BordersGold88 = new("faeac9df");
    internal static readonly Color BordersGold92 = new("fff3d6ff");
    internal static readonly Color BordersIce70 = new("97cbcd29");
    internal static readonly Color CoastalRisk = new("da5371");
    internal static readonly Color DeterrenceIconsBlue9 = new("101820");
    internal static readonly Color Drought = new("e88941");
    internal static readonly Color Drowned = new("16455f");
    internal static readonly Color DrySpell = new("be6220");
    internal static readonly Color FlashFlood = new("367eff");
    internal static readonly Color Flooded = new("69cdff");
    internal static readonly Color FreightBlue9 = new("0c1823");
    internal static readonly Color FreightGold83 = new("ffe1a6");
    internal static readonly Color FxGold70 = new(1, 0.8f, 0.4f);
    internal static readonly Color FxGold85 = new(1f, 0.95f, 0.7f);
    internal static readonly Color FxGold92 = new(1, 0.95f, 0.85f);
    internal static readonly Color FxGrey24 = new(0.25f, 0.23f, 0.22f);
    internal static readonly Color FxGrey32 = new(0.36f, 0.31f, 0.28f);
    internal static readonly Color FxGrey52 = new(0.58f, 0.51f, 0.45f);
    internal static readonly Color FxGrey90 = new(0.9f, 0.9f, 0.9f);
    internal static readonly Color FxOchre60 = new(1f, 0.6f, 0.2f);
    internal static readonly Color FxOchre79 = new(0.86f, 0.8f, 0.72f);
    internal static readonly Color FxOlive98 = new(1, 1, 0.95f);
    internal static readonly Color FxWhite100Alpha70 = new(1, 1, 1, 0.7f);
    internal static readonly Color Heat = new("f1ce72");
    internal static readonly Color Hurricane = new("ef55db");
    internal static readonly Color IntelBlack0 = new(0, 0, 0);
    internal static readonly Color IntelBlue15 = new("1f262c");
    internal static readonly Color IntelBlue29 = new("27466b");
    internal static readonly Color IntelBlue39 = new("2f5f9a");
    internal static readonly Color IntelBlue81 = new("9cc6ff");
    internal static readonly Color IntelCyan4 = new(0.02f, 0.05f, 0.04f);
    internal static readonly Color IntelCyan86 = new("b8fff5");
    internal static readonly Color IntelGold59 = new("e0b24b");
    internal static readonly Color IntelGrey6 = new(0.06f, 0.06f, 0.06f);
    internal static readonly Color IntelGrey6Alpha85 = new(0.06f, 0.06f, 0.06f, 0.85f);
    internal static readonly Color IntelIce36 = new("2a8c8c");
    internal static readonly Color IntelIce55 = new("6fa7a0");
    internal static readonly Color IntelIce58 = new("47e0d0");
    internal static readonly Color IntelIce6Alpha90 = new(0.05f, 0.08f, 0.08f, 0.9f);
    internal static readonly Color IntelOchre52 = new("d9902f");
    internal static readonly Color IntelRed48 = new("c8402f");
    internal static readonly Color IntelRed61 = new("ff4a3a");
    internal static readonly Color IntelTeal43 = new("2fae6e");
    internal static readonly Color IntelTeal59 = new("4be08a");
    internal static readonly Color IntelViolet50 = new("7b4fb0");
    internal static readonly Color IntelViolet74 = new("b27bff");
    internal static readonly Color LabelsBlue14 = new("132232");
    internal static readonly Color LabelsBlue8 = new(0.05f, 0.07f, 0.1f);
    internal static readonly Color LabelsGold74 = new("ffd27a");
    internal static readonly Color LabelsGold91 = new("ffefd3");
    internal static readonly Color Lettering = new("fff5df");
    internal static readonly Color LowRisk = new("556c72");
    internal static readonly Color MapViewGold73 = new("ffda77");
    internal static readonly Color MapViewGold74 = new("ffdc7b");
    internal static readonly Color MapViewOchre10 = new("231b10b0");
    internal static readonly Color MapViewOchre9 = new("251809cc");
    internal static readonly Color ModelAzure43 = new("4f7a8a");
    internal static readonly Color ModelAzure91 = new(0.82f, 0.94f, 1);
    internal static readonly Color ModelAzure94 = new(0.87f, 0.97f, 1);
    internal static readonly Color ModelBlack0Alpha22 = new(0, 0, 0, 0.22f);
    internal static readonly Color ModelBlack0Alpha38 = new(0,0,0,0.38f);
    internal static readonly Color ModelBlack0Alpha75 = new(0, 0, 0, 0.75f);
    internal static readonly Color ModelBlue15 = new("1c2a33");
    internal static readonly Color ModelBlue22 = new("2a3a48");
    internal static readonly Color ModelBlue48 = new("3f6fb4");
    internal static readonly Color ModelBlue82Alpha80 = new(0.7f, 0.85f, 0.95f, 0.8f);
    internal static readonly Color ModelBlue88Alpha45 = new(0.75f, 0.88f, 1f, 0.45f);
    internal static readonly Color ModelBlue88Alpha55 = new(0.75f, 0.85f, 1f, 0.55f);
    internal static readonly Color ModelBlue98Alpha30 = new(0.95f, 0.97f, 1f, 0.3f);
    internal static readonly Color ModelBlue98Alpha80 = new(0.95f, 0.97f, 1f, 0.8f);
    internal static readonly Color ModelGold51 = new("c9a03c");
    internal static readonly Color ModelGold51S57 = new("c99a3a");
    internal static readonly Color ModelGold54Alpha50 = new(0.62f, 0.56f, 0.46f, 0.5f);
    internal static readonly Color ModelGold60Alpha90 = new(1f, 0.75f, 0.2f, 0.9f);
    internal static readonly Color ModelGold62 = new("e3c15a");
    internal static readonly Color ModelGold70 = new(1f, 0.82f, 0.4f);
    internal static readonly Color ModelGold70Alpha80 = new(1f, 0.85f, 0.4f, 0.8f);
    internal static readonly Color ModelGold74 = new("ffe27a");
    internal static readonly Color ModelGold78 = new(1f, 0.9f, 0.55f);
    internal static readonly Color ModelGold87 = new("e6e2d6");
    internal static readonly Color ModelGold88 = new("e8e4d8");
    internal static readonly Color ModelGrey11 = new("1c1c1c");
    internal static readonly Color ModelGrey130Alpha90 = new(1.3f, 1.3f, 1.3f, 0.9f);
    internal static readonly Color ModelGrey15 = new(0.16f, 0.14f, 0.13f);
    internal static readonly Color ModelGrey17 = new("2a2d2f");
    internal static readonly Color ModelGrey24 = new(0.25f, 0.24f, 0.23f);
    internal static readonly Color ModelGrey28 = new("3d4650");
    internal static readonly Color ModelGrey31 = new("4a5056");
    internal static readonly Color ModelGrey40 = new("5d6670");
    internal static readonly Color ModelGrey57 = new("8a9298");
    internal static readonly Color ModelGrey62 = new("98a0a6");
    internal static readonly Color ModelGrey80 = new(0.8f, 0.8f, 0.8f);
    internal static readonly Color ModelGrey80Alpha60 = new(0.8f, 0.8f, 0.8f, 0.6f);
    internal static readonly Color ModelGrey85 = new("d8dcd4");
    internal static readonly Color ModelGrey85Alpha70 = new(0.85f, 0.85f, 0.85f, 0.7f);
    internal static readonly Color ModelGrey8Alpha85 = new(0.08f, 0.08f, 0.08f, 0.85f);
    internal static readonly Color ModelLeaf11 = new("1d2117");
    internal static readonly Color ModelLime23 = new("3f4530");
    internal static readonly Color ModelLime32 = new("5b6141");
    internal static readonly Color ModelLime39 = new("6e7550");
    internal static readonly Color ModelMint44 = new("4f8f4f");
    internal static readonly Color ModelNavy98Alpha80 = new(0.96f, 0.97f, 1f, 0.8f);
    internal static readonly Color ModelNavy98Alpha95 = new(0.96f, 0.97f, 1f, 0.95f);
    internal static readonly Color ModelOchre10 = new(0.12f, 0.1f, 0.08f);
    internal static readonly Color ModelOchre20 = new(0.25f, 0.2f, 0.15f);
    internal static readonly Color ModelOchre55 = new(1f, 0.45f, 0.1f);
    internal static readonly Color ModelOchre57 = new(1f, 0.55f, 0.15f);
    internal static readonly Color ModelOchre60 = new(1f, 0.7f, 0.2f);
    internal static readonly Color ModelOchre64 = new("c9a27e");
    internal static readonly Color ModelOchre65Alpha90 = new(1f, 0.7f, 0.3f, 0.9f);
    internal static readonly Color ModelOrange47 = new("b5573a");
    internal static readonly Color ModelRed55 = new(0.95f, 0.25f, 0.15f);
    internal static readonly Color ModelRed57 = new(1f, 0.22f, 0.15f);
    internal static readonly Color ModelWhite100Alpha22 = new(1, 1, 1, 0.22f);
    internal static readonly Color ModelWhite100Alpha35 = new(1, 1, 1, 0.35f);
    internal static readonly Color ModelWhite100Alpha45 = new(1, 1, 1, 0.45f);
    internal static readonly Color ModelWhite100Alpha50 = new(1, 1, 1, 0.5f);
    internal static readonly Color ModelWhite100Alpha55 = new(1, 1, 1, 0.55f);
    internal static readonly Color ModelWhite100Alpha60 = new(1, 1, 1, 0.6f);
    internal static readonly Color NoDeterrent = new("2b3338");
    internal static readonly Color PlacesAzure46 = new("4f8f9a");
    internal static readonly Color PlacesAzure51 = new("6d8796");
    internal static readonly Color PlacesAzure56 = new("7097ac");
    internal static readonly Color PlacesAzure75 = new("b5c7ca");
    internal static readonly Color PlacesBlack0Alpha25 = new(0, 0, 0, 0.25f);
    internal static readonly Color PlacesBlue21 = new("263446a8");
    internal static readonly Color PlacesBlue33 = new("475461");
    internal static readonly Color PlacesBlue7 = new("08101d72");
    internal static readonly Color PlacesGold55 = new("d9a640");
    internal static readonly Color PlacesGold60 = new("d9b45a");
    internal static readonly Color PlacesGold66 = new("b9ae98");
    internal static readonly Color PlacesGold72 = new(1f, 0.8f, 0.45f);
    internal static readonly Color PlacesGold79 = new("ffdb93");
    internal static readonly Color PlacesGold80 = new("d6d1c4");
    internal static readonly Color PlacesGold81 = new("ded3bf");
    internal static readonly Color PlacesGold85 = new("e4dccb");
    internal static readonly Color PlacesGold92 = new("f3efe2");
    internal static readonly Color PlacesGold93 = new("f1efe8");
    internal static readonly Color PlacesGold95 = new("f7f5ef");
    internal static readonly Color PlacesGrey20Alpha80 = new(0.2f, 0.2f, 0.2f, 0.8f);
    internal static readonly Color PlacesGrey23Alpha90 = new(0.22f, 0.23f, 0.24f, 0.9f);
    internal static readonly Color PlacesGrey26 = new("3d4a44");
    internal static readonly Color PlacesGrey27 = new("454448");
    internal static readonly Color PlacesGrey35 = new("615b52");
    internal static readonly Color PlacesGrey35S11 = new("4f5a63");
    internal static readonly Color PlacesGrey37 = new("615e5b");
    internal static readonly Color PlacesGrey38 = new("5a5f66");
    internal static readonly Color PlacesGrey50 = new("6f8a8f");
    internal static readonly Color PlacesGrey56 = new("8c8f91");
    internal static readonly Color PlacesOchre34 = new("765838");
    internal static readonly Color PlacesOchre36 = new("6f5a4a");
    internal static readonly Color PlacesOchre76 = new("efcc94");
    internal static readonly Color PlacesOrange44 = new("9e5642");
    internal static readonly Color PlacesOrange48 = new("b4553f");
    internal static readonly Color PlacesOrange50 = new("b96146");
    internal static readonly Color PlacesRed60 = new(1, 0.2f, 0.2f);
    internal static readonly Color PlacesWhite100Alpha75 = new(1, 1, 1, 0.75f);
    internal static readonly Color RoutesBlue14 = new("112334c4");
    internal static readonly Color RuinsBlack0Alpha85 = new(0, 0, 0, 0.85f);
    internal static readonly Color RuinsGold53 = new("e0b030");
    internal static readonly Color RuinsGold80 = new("d8d2c0");
    internal static readonly Color RuinsGold88 = new("e8e4da");
    internal static readonly Color RuinsGold91 = new("fff2cf");
    internal static readonly Color RuinsGrey10 = new(0.1f, 0.1f, 0.1f);
    internal static readonly Color RuinsGrey20 = new(0.2f, 0.2f, 0.2f);
    internal static readonly Color RuinsGrey30 = new(0.3f, 0.3f, 0.3f);
    internal static readonly Color RuinsGrey36 = new(0.4f, 0.38f, 0.33f);
    internal static readonly Color RuinsGrey43 = new(0.45f, 0.43f, 0.41f);
    internal static readonly Color RuinsGrey46 = new(0.5f, 0.47f, 0.43f);
    internal static readonly Color RuinsGrey50 = new(0.55f, 0.5f, 0.45f);
    internal static readonly Color RuinsGrey95 = new(0.95f, 0.95f, 0.95f);
    internal static readonly Color RuinsJade72 = new("8fe09a");
    internal static readonly Color RuinsOchre39 = new("8a6a3e");
    internal static readonly Color RuinsOchre57 = new(0.75f, 0.6f, 0.4f);
    internal static readonly Color RuinsOchre65 = new("f2b45a");
    internal static readonly Color RuinsOchre7Alpha90 = new(0.08f, 0.07f, 0.06f, 0.9f);
    internal static readonly Color RuinsOrange10Alpha35 = new(0.12f, 0.1f, 0.09f, 0.35f);
    internal static readonly Color RuinsOrange65 = new("f28a5a");
    internal static readonly Color RuinsRed49 = new("d23a2a");
    internal static readonly Color SeaAzure81 = new("9fe4ff");
    internal static readonly Color SeaWall = new("52cab4");
    internal static readonly Color SightNavy14 = new("101e364f");
    internal static readonly Color Storm = new("926be1");
    internal static readonly Color UnitGalleryBlue17 = new("142d42");
    internal static readonly Color UnitGalleryBlue21 = new("263744");
    internal static readonly Color UnitGalleryBlue21S50 = new("1b3550");
    internal static readonly Color UnitGalleryBlue9 = new("0b1622");
    internal static readonly Color UnitGalleryCyan17 = new("25322e");
    internal static readonly Color UnitGalleryGold62 = new("ffd23f");
    internal static readonly Color UnitGalleryGold81 = new("eed8ad");
    internal static readonly Color UnitGalleryGreen20 = new("2f3a2b");
    internal static readonly Color UnitGalleryLime27 = new("4b5236");
    internal static readonly Color UnitGalleryLime40 = new("6f7a52");
    internal static readonly Color UnitGalleryOchre35 = new("6d5a45");
    internal static readonly Color UnitGalleryRed65 = new("ff5a4a");
    internal static readonly Color WarRed48Alpha22 = new(0.9f, 0.1f, 0.05f, 0.22f);
    internal static readonly Color WarRed59Alpha90 = new(1f, 0.28f, 0.18f, 0.9f);
    internal static readonly Color WarRed59Alpha95 = new(1f, 0.28f, 0.18f, 0.95f);
    internal static readonly Color WarRed8Alpha80 = new(0.15f, 0.02f, 0.02f, 0.8f);
}
