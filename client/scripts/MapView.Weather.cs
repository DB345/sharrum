using Godot;
using Meridian.Sim.Map;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

public partial class MapView
{
    private const int ForecastWidth = 128;
    private ShaderMaterial? _surface, _ocean;
    private ImageTexture? _forecast, _relief, _water;
    private Image? _pixels;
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

    private void BuildSurface()
    {
        // Skip GPU resources during headless campaign checks.
        if (DisplayServer.GetName() == "headless") return;
        _relief = Atlas("relief.jpg");
        _water = Atlas("water.png");
        int rows = (_mapData.Provinces.Count + ForecastWidth - 1) / ForecastWidth;
        _readings = new byte[ForecastWidth * rows * 4];
        _pixels = Image.CreateEmpty(ForecastWidth, rows, false, Image.Format.Rgba8);
        _forecast = ImageTexture.CreateFromImage(_pixels);
        using var shader = new Shader { Code = System.Text.Encoding.UTF8.GetString(Asset("land.gdshader")) };
        _surface = new ShaderMaterial { Shader = shader };
        _surface.SetShaderParameter("extent", new Vector2(_geo.Width, _geo.Height));
        _surface.SetShaderParameter("relief", _relief);
        _surface.SetShaderParameter("water", _water);
        _surface.SetShaderParameter("forecast", _forecast);
        _surface.SetShaderParameter("weather", ShowWeather);
        using var ocean = new Shader { Code = System.Text.Encoding.UTF8.GetString(Asset("ocean.gdshader")) };
        _ocean = new ShaderMaterial { Shader = ocean };
        _ocean.SetShaderParameter("extent", new Vector2(_geo.Width, _geo.Height));
        _ocean.SetShaderParameter("relief", _relief);
    }

    public void SetWeather(bool visible)
    {
        ShowWeather = visible;
        _surface?.SetShaderParameter("weather", ShowWeather);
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
            _readings[i + 3] = (_snap.ClimateRisks[p.Id - 1].Cover ?? p.Terrain) switch
            {
                Terrain.Forest or Terrain.Jungle => 100,
                Terrain.Desert => 255,
                _ => 0
            };
        }
        _pixels!.SetData(ForecastWidth, _pixels.GetHeight(), false, Image.Format.Rgba8, _readings);
        _forecast!.Update(_pixels);
        _surface.SetShaderParameter("drift", (float)(_snap.Date.DayNumber % 4096));
    }

    public override void _ExitTree()
    {
        _ocean?.Dispose();
        _surface?.Dispose();
        _forecast?.Dispose();
        _pixels?.Dispose();
        _relief?.Dispose();
        _water?.Dispose();
    }
}
