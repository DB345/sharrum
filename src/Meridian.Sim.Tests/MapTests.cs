using Meridian.Sim.Map;
using Meridian.Sim.Naming;

namespace Meridian.Sim.Tests;

public class MapTests
{
    private static MapData Map => Simulation.MapFor(TestContent.Load());
    private static NamingData Naming => NamingData.Load(TestContent.Load());

    [Fact]
    public void ProvinceCountIsInTheTargetRange()
    {
        Assert.InRange(Map.Provinces.Count, 3500, 4500);
    }

    [Fact]
    public void EveryProvinceHasAnOwnerThatExists()
    {
        var sim = Simulation.NewGame(TestContent.Load(), 1);
        foreach (var p in Map.Provinces)
        {
            Assert.InRange(p.StartOwner, 1, Map.Countries.Count);
            Assert.Equal(p.StartOwner, sim.View.ProvinceOwner(p.Id));
            Assert.Equal(p.StartOwner, sim.View.ProvinceController(p.Id));
            Assert.Contains(p.StartOwner, sim.View.ProvinceCores(p.Id));
        }
        // every country owns at least one province
        var owners = Map.Provinces.Select(p => p.StartOwner).ToHashSet();
        Assert.All(Map.Countries, c => Assert.Contains(c.Id, owners));
    }

    [Fact]
    public void AdjacencyIsSymmetric()
    {
        foreach (var p in Map.Provinces)
        {
            foreach (var n in p.Neighbors) Assert.Contains(p.Id, Map.Province(n).Neighbors);
            foreach (var n in p.Straits) Assert.Contains(p.Id, Map.Province(n).Straits);
            foreach (var z in p.SeaNeighbors) Assert.Contains(p.Id, Map.SeaZone(z).CoastalProvinces);
        }
        foreach (var z in Map.SeaZones)
            foreach (var n in z.Neighbors) Assert.Contains(z.Id, Map.SeaZone(n).Neighbors);
    }

    [Fact]
    public void NoOrphanProvinces()
    {
        var orphans = Map.Provinces.Where(p => p.Neighbors.Count == 0 && p.SeaNeighbors.Count == 0 && p.Straits.Count == 0).Select(p => $"{p.Id} {p.Name}").ToList();
        Assert.True(orphans.Count == 0, "Orphans: " + string.Join(", ", orphans));
    }

    [Fact]
    public void EveryCountryHasACapitalItOwns()
    {
        foreach (var c in Map.Countries)
        {
            Assert.InRange(c.Capital, 1, Map.Provinces.Count);
            Assert.Equal(c.Id, Map.Province(c.Capital).StartOwner);
            Assert.Equal(Terrain.Urban, Map.Province(c.Capital).Terrain);
        }
    }

    [Fact]
    public void CountriesCarryTheirReal1999Names()
    {
        string NameOf(string realRef) => Map.Countries.Single(c => c.RealRef == realRef).Name;
        Assert.Equal("Germany", NameOf("DEU"));
        Assert.Equal("United States", NameOf("USA"));
        Assert.Equal("Yugoslavia", NameOf("SRB"));
        Assert.Equal("East Timor", NameOf("TLS"));
        Assert.Equal("American", Map.Countries.Single(c => c.RealRef == "USA").Adjective);
        foreach (var c in Map.Countries)
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Name));
            Assert.False(string.IsNullOrWhiteSpace(c.Adjective));
            Assert.NotEqual(c.RealRef, c.Name);
        }
        Assert.Equal(Map.Countries.Count, Map.Countries.Select(c => RealNameFilter.Normalize(c.Name)).Distinct().Count());
    }

    [Fact]
    public void NoDisplayedNameMatchesARealCountryName()
    {
        var filter = new RealNameFilter(Naming.ForbiddenNames);
        var names = Map.Provinces.Select(p => ("province", p.Name))
            .Concat(Map.Areas.Select(a => ("area", a.Name)))
            .Concat(Map.Regions.Select(r => ("region", r.Name)))
            .Concat(Map.Continents.Select(c => ("continent", c.Name)))
            .Concat(Map.SeaZones.Select(z => ("sea zone", z.Name)))
            .Concat(Map.Chokepoints.Select(c => ("chokepoint", c.Name)));
        var bad = names.Where(n => filter.EqualsReal(n.Item2)).Select(n => $"{n.Item1} '{n.Item2}'").ToList();
        Assert.True(bad.Count == 0, "Real country names displayed: " + string.Join(", ", bad));
    }

    [Theory]
    [InlineData("France")]
    [InlineData("Germany")]
    [InlineData("Yugoslavia")]
    [InlineData("United States")]
    [InlineData("Frannce")]   // trivial misspelling
    [InlineData("Germanyy")]
    [InlineData("Kenyaa")]
    public void FilterRejectsRealNamesAndMisspellings(string name)
    {
        Assert.NotNull(new RealNameFilter(Naming.ForbiddenNames).TooCloseToReal(name));
    }

    [Fact]
    public void FlagsAndColoursAreSetAndFlagsAreUnique()
    {
        foreach (var c in Map.Countries)
        {
            Assert.Matches("^#[0-9a-f]{6}$", c.Color);
            Assert.NotNull(c.Flag);
            Assert.InRange(c.Flag!.Colors.Count, 2, 3);
        }
        var keys = Map.Countries.Select(c => $"{c.Flag!.Pattern}|{string.Join(",", c.Flag.Colors)}|{c.Flag.Emblem}").ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    [Fact]
    public void NeighbouringCountriesHaveDifferentColours()
    {
        int same = 0, pairs = 0;
        foreach (var p in Map.Provinces)
            foreach (var n in p.Neighbors)
            {
                var a = Map.Country(p.StartOwner);
                var b = Map.Country(Map.Province(n).StartOwner);
                if (a.Id >= b.Id) continue;
                pairs++;
                if (a.Color == b.Color) same++;
            }
        Assert.Equal(0, same);
        Assert.True(pairs > 0);
    }

    [Fact]
    public void SeaZonesAreInRangeAndConnected()
    {
        Assert.InRange(Map.SeaZones.Count, 250, 350);
        var comps = Components(Map.SeaZones.Select(z => z.Id), id => Map.SeaZone(id).Neighbors);
        var main = comps.MaxBy(c => c.Count)!;
        Assert.True(main.Count >= Map.SeaZones.Count - 6);
        foreach (var c in comps.Where(c => c != main))
            Assert.All(c, id => Assert.Contains("Caspian", Map.SeaZone(id).Name)); // only landlocked seas are separate
    }

    [Theory]
    [InlineData("hormuz")]
    [InlineData("malacca")]
    [InlineData("suez")]
    [InlineData("panama")]
    [InlineData("bosporus")]
    [InlineData("gibraltar")]
    [InlineData("danish_straits")]
    public void KeyChokepointsAreFlagged(string id)
    {
        var c = Map.Chokepoints.Single(x => x.Id == id);
        Assert.NotEmpty(c.SeaZones);
        Assert.NotEmpty(c.ControllingProvinces);
        Assert.Contains(c.SeaZones, z => Map.SeaZone(z).Chokepoint == id || c.Links.Count > 0);
    }

    [Fact]
    public void AreasRegionsAndContinentsNest()
    {
        foreach (var a in Map.Areas)
        {
            Assert.InRange(a.Provinces.Count, 1, 15);
            Assert.Single(a.Provinces.Select(p => Map.Province(p).StartOwner).Distinct());
            Assert.Contains(a.Id, Map.Region(a.Region).Areas);
        }
        foreach (var r in Map.Regions) Assert.Contains(r.Id, Map.Continent(r.Continent).Regions);
        // areas of countries big enough to have them are 5-15 provinces (a few island leftovers allowed)
        var sizeByOwner = Map.Provinces.GroupBy(p => p.StartOwner).ToDictionary(g => g.Key, g => g.Count());
        var bigCountryAreas = Map.Areas.Where(a => sizeByOwner[Map.Province(a.Provinces[0]).StartOwner] > 15).ToList();
        var ok = bigCountryAreas.Count(a => a.Provinces.Count >= 5);
        Assert.True(ok >= 0.9 * bigCountryAreas.Count, $"{ok}/{bigCountryAreas.Count} areas have 5-15 provinces.");
        Assert.InRange(Map.Continents.Count, 5, 7);
    }

    [Fact]
    public void EveryTerrainAndClimateAppears()
    {
        foreach (var t in Enum.GetValues<Terrain>()) Assert.Contains(Map.Provinces, p => p.Terrain == t);
        foreach (var c in Enum.GetValues<Climate>()) Assert.Contains(Map.Provinces, p => p.Climate == c);
        foreach (var e in Enum.GetValues<Elevation>()) Assert.Contains(Map.Provinces, p => p.Elevation == e);
        Assert.InRange(Map.Provinces.Count(p => p.Coastal), Map.Provinces.Count / 5, Map.Provinces.Count * 3 / 4);
    }

    /// <summary>
    /// 1999 borders (GDD §2): the country holding the capital at (lon, lat) has the land area of its 1999 borders,
    /// e.g. Serbia includes Montenegro and Kosovo; Sudan includes South Sudan.
    /// </summary>
    [Theory]
    [InlineData(20.46, 44.82, 95_000, 112_000)]      // Serbia and Montenegro (with Kosovo)
    [InlineData(32.53, 15.59, 2_300_000, 2_700_000)] // Sudan including the south
    [InlineData(45.34, 2.04, 590_000, 700_000)]      // Somalia including Somaliland
    [InlineData(30.52, 50.45, 575_000, 640_000)]     // Ukraine including Crimea
    [InlineData(-6.84, 34.02, 650_000, 780_000)]     // Morocco administering Western Sahara
    [InlineData(33.38, 35.17, 8_000, 10_500)]        // Cyprus as one island
    public void Borders1999(double lon, double lat, int minKm2, int maxKm2)
    {
        int owner = Nearest(lon, lat).StartOwner;
        long total = Map.Provinces.Where(p => p.StartOwner == owner).Sum(p => (long)p.AreaKm2);
        Assert.InRange(total, minKm2, maxKm2);
    }

    [Fact]
    public void HongKongIsAlreadyTransferred()
    {
        var hk = Map.Provinces.Where(p => p.Name.StartsWith("Hong Kong", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(hk);
        Assert.All(hk, p => Assert.Equal(Nearest(116.40, 39.90).StartOwner, p.StartOwner));
    }

    [Fact]
    public void MacauIsNotYetTransferredAndEastTimorIsTransitional()
    {
        var macau = Map.Provinces.Where(p => p.Name.Contains("Maca", StringComparison.OrdinalIgnoreCase) && p.Lon > 113 && p.Lon < 114).ToList();
        Assert.NotEmpty(macau);
        Assert.All(macau, p => Assert.Equal(Nearest(-9.14, 38.72).StartOwner, p.StartOwner));
        var dili = Nearest(125.57, -8.56);
        Assert.Equal("transitional", Map.Country(dili.StartOwner).Status);
        Assert.NotEqual(Nearest(106.8, -6.2).StartOwner, dili.StartOwner);
    }

    private static ProvinceDef Nearest(double lon, double lat) =>
        Map.Provinces.MinBy(p => Math.Pow((p.Lon - lon) * Math.Cos(lat * Math.PI / 180), 2) + Math.Pow(p.Lat - lat, 2))!;

    private static List<List<int>> Components(IEnumerable<int> ids, Func<int, IReadOnlyList<int>> neighbours)
    {
        var seen = new HashSet<int>();
        var result = new List<List<int>>();
        foreach (var s in ids)
        {
            if (!seen.Add(s)) continue;
            var comp = new List<int>();
            var stack = new Stack<int>(new[] { s });
            while (stack.Count > 0)
            {
                var x = stack.Pop();
                comp.Add(x);
                foreach (var y in neighbours(x)) if (seen.Add(y)) stack.Push(y);
            }
            result.Add(comp);
        }
        return result;
    }
}
