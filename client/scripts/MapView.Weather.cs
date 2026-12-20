using Godot;
using Meridian.Sim.EnvironmentModel;
using Meridian.Sim.Map;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

public partial class MapView
{
    private const int ForecastWidth = 128;
    private ShaderMaterial? _surface, _ocean;
    private ImageTexture? _forecast, _relief, _water, _landform, _grain, _shelf, _depth, _biomes;
    private Image? _pixels;
    private Color[] _palette = [];
    private byte[] _readings = [];
    public bool ShowWeather { get; private set; } = true;
    private SeasonalWeather Weather => new(_snap.Date, _snap.EnergyWorld?.Climate.Temperature ?? 1);
    public string Conditions(int province)
    {
        var current = Weather.At(_mapData.Province(province)).Description;
        var effect = _snap.ClimateRisks[province - 1].Impact();
        return effect.Length == 0 ? current : $"{current}\nMonthly impact\n{effect}";
    }

    private static byte[] Asset(string name)
    {
        using var file = typeof(MapView).Assembly.GetManifestResourceStream(name)!;
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private static ImageTexture Atlas(string name)
    {
        using var image = new Image();
        var bytes = Asset(name);
        var error = name.EndsWith(".jpg", System.StringComparison.Ordinal)
            ? image.LoadJpgFromBuffer(bytes) : image.LoadPngFromBuffer(bytes);
        if (error != Error.Ok) throw new System.IO.InvalidDataException(name);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    // Both fields are spatial data sampled in Miller coordinates. Neither changes picking geometry.
    private static ImageTexture ReadGrid(string name, int w, int h, Image.Format format)
    {
        using var data = new System.IO.MemoryStream(Asset(name));
        using var zipped = new System.IO.Compression.GZipStream(data, System.IO.Compression.CompressionMode.Decompress);
        using var input = new System.IO.BinaryReader(zipped);
        int width = input.ReadInt32(), height = input.ReadInt32();
        if (width != w || height != h) throw new System.IO.InvalidDataException($"Invalid grid size in {name}");
        int count = w * h * (format == Image.Format.R8 ? 1 : 4);
        var plane = input.ReadBytes(count);
        if (plane.Length != count) throw new System.IO.InvalidDataException($"Incomplete grid in {name}");
        using var image = Image.CreateFromData(width, height, false, format, plane);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    private void BuildSurface()
    {
        // Skip GPU resources during headless campaign checks.
        if (DisplayServer.GetName() == "headless") return;
        _relief = Atlas("relief.jpg");
        _water = Atlas("water.png");
        _landform = Atlas("landform.jpg");
        _grain = Atlas("grain.png");
        _shelf = Atlas("shelf.png");
        _depth = ReadGrid("depth.grid.gz",4096,2120,Image.Format.R8);
        _biomes = ReadGrid("biomes.grid.gz",2048,1060,Image.Format.Rgba8);
        int rows = (_mapData.Provinces.Count + ForecastWidth - 1) / ForecastWidth;
        // Upper half stores daily weather. Lower half stores current terrain RGB
        // and a monthly hazard code at the same column, half a texture below.
        rows *= 2;
        var kinds = System.Enum.GetValues<Terrain>();
        _palette = new Color[kinds.Length];
        foreach (var kind in kinds)
            _palette[(int)kind] = DefColor("client.terrain_colors." + kind.ToString().ToLowerInvariant());
        _readings = new byte[ForecastWidth * rows * 4];
        _pixels = Image.CreateEmpty(ForecastWidth, rows, false, Image.Format.Rgba8);
        _forecast = ImageTexture.CreateFromImage(_pixels);
        using var shader = new Shader { Code = System.Text.Encoding.UTF8.GetString(Asset("land.gdshader")) };
        _surface = new ShaderMaterial { Shader = shader };
        _surface.SetShaderParameter("extent", new Vector2(_geo.Width, _geo.Height));
        _surface.SetShaderParameter("relief", _relief);
        _surface.SetShaderParameter("water", _water);
        _surface.SetShaderParameter("landform", _landform);
        _surface.SetShaderParameter("paper", _grain);
        _surface.SetShaderParameter("shore", _shelf);
        _surface.SetShaderParameter("forecast", _forecast);
        _surface.SetShaderParameter("biomes", _biomes);
        _surface.SetShaderParameter("weather", ShowWeather);
        using var ocean = new Shader { Code = System.Text.Encoding.UTF8.GetString(Asset("ocean.gdshader")) };
        _ocean = new ShaderMaterial { Shader = ocean };
        _ocean.SetShaderParameter("extent", new Vector2(_geo.Width, _geo.Height));
        _ocean.SetShaderParameter("paper", _grain);
        _ocean.SetShaderParameter("shore", _shelf);
        _ocean.SetShaderParameter("bathymetry", _depth);
        _ocean.SetShaderParameter("weather", ShowWeather);
    }

    public void SetPoliticalOpacity(int percent)
        => _surface?.SetShaderParameter("political_opacity", percent / 100f);

    public void SetWeather(bool visible)
    {
        ShowWeather = visible;
        _surface?.SetShaderParameter("weather", ShowWeather);
        _ocean?.SetShaderParameter("weather", ShowWeather);
    }

    private void UpdateSurface()
    {
        if (_surface == null || Mode is not (MapMode.Political or MapMode.Terrain)) return;
        var today = Weather;
        foreach (var p in _mapData.Provinces)
        {
            var reading = today.At(p);
            int i = (p.Id - 1) * 4;
            _readings[i] = (byte)(255 * reading.SnowCover);
            _readings[i + 1] = (byte)(255 * reading.Wetness);
            _readings[i + 2] = (byte)(255 * reading.Autumn);
            var risk = _snap.ClimateRisks[p.Id - 1];
            var terrain = risk.Cover ?? p.Terrain;
            int j = i + _readings.Length / 2;
            var tint = _palette[(int)terrain];
            _readings[j] = (byte)tint.R8;
            _readings[j + 1] = (byte)tint.G8;
            _readings[j + 2] = (byte)tint.B8;
            _readings[j + 3] = risk.Hazards == Exposure.Flooded ? (byte)255 : risk.Event switch
            {
                WeatherEvent.FlashFlood => (byte)192,
                WeatherEvent.Hurricane or WeatherEvent.Storm => (byte)128,
                _ => risk.DroughtLoss > 0 ? (byte)64 : (byte)0
            };
            // The high bit switches off historical cover after a simulated terrain change.
            int kind = terrain switch
            {
                Terrain.Forest => 1, Terrain.Jungle => 2, Terrain.Mountains => 3,
                Terrain.Hills => 4, Terrain.Tundra => 5, Terrain.Desert => 6,
                Terrain.Marsh => 7, _ => 0
            };
            _readings[i + 3] = (byte)(kind + (terrain != p.Terrain ? 128 : 0));
        }
        _pixels!.SetData(ForecastWidth, _pixels.GetHeight(), false, Image.Format.Rgba8, _readings);
        _forecast!.Update(_pixels);
        _surface.SetShaderParameter("drift", (float)(_snap.Date.DayNumber % 4096));
    }

    /// <summary>What the sky is doing over a province for unit models: snow where it lies, rain where the ground is soaked.</summary>
    public Ui.UnitModels.Sky SkyAt(int province)
    {
        if (!ShowWeather) return Ui.UnitModels.Sky.Clear;
        var w = Weather.At(_mapData.Province(province));
        return w.SnowCover > 0.3 ? Ui.UnitModels.Sky.Snow : w.Wetness > 0.65 ? Ui.UnitModels.Sky.Rain : Ui.UnitModels.Sky.Clear;
    }

    /// <summary>
    /// Rough seas: a storm on any coast of the zone, winter gales at high latitudes, or the tropical cyclone season.
    /// </summary>
    public bool RoughSea(int zone)
    {
        if (!ShowWeather) return false;
        var z = _mapData.SeaZone(zone);
        foreach (int p in z.CoastalProvinces)
            if (_snap.ClimateRisks[p - 1].Event is WeatherEvent.Storm or WeatherEvent.Hurricane) return true;
        int m = _snap.Date.Month;
        bool northWinter = m is 12 or 1 or 2, southWinter = m is 6 or 7 or 8;
        double lat = z.Lat;
        if (lat > 42 && northWinter || lat < -42 && southWinter) return true;
        return lat is > 10 and < 30 && m is 8 or 9 or 10 && lat > 0 || lat is < -10 and > -30 && m is 1 or 2 or 3 && lat < 0;
    }

    public override void _ExitTree()
    {
        _urbanPixels?.Dispose();
        _urbanTexture?.Dispose();
        _smokeMaterial?.Dispose();
        _ocean?.Dispose();
        _surface?.Dispose();
        _forecast?.Dispose();
        _pixels?.Dispose();
        _relief?.Dispose();
        _water?.Dispose();
        _landform?.Dispose();
        _grain?.Dispose();
        _shelf?.Dispose();
        _depth?.Dispose();
        _biomes?.Dispose();
    }
}
