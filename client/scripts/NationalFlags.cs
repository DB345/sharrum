using System;
using System.IO;
using Godot;
using Meridian.Sim.Map;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

/// <summary>Shared atlas embedded in the client so headless builds need no editor import.</summary>
public sealed class NationalFlags : IDisposable
{
    private readonly ImageTexture _atlas;
    private readonly string[] _keys;
    private readonly MapData _map;

    public NationalFlags(MapData map)
    {
        _map = map;
        var assembly = typeof(NationalFlags).Assembly;
        using var index = new StreamReader(assembly.GetManifestResourceStream("flags.txt")!);
        _keys = index.ReadToEnd().Trim().Split(' ');
        using var stream = assembly.GetManifestResourceStream("flags.png")!;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        using var image = new Image();
        if (image.LoadPngFromBuffer(bytes) != Error.Ok) throw new InvalidDataException("Invalid flag atlas.");
        _atlas = ImageTexture.CreateFromImage(image);
    }

    public void Show(FlagView view, NationSnapshot nation)
    {
        var initial = nation.Id > 0 && nation.Id <= _map.Countries.Count ? _map.Country(nation.Id) : null;
        int slot = initial?.Name == nation.Name ? Array.IndexOf(_keys, initial.RealRef) : -1;
        view.SetDesign(nation.Flag, slot < 0 ? null : _atlas,
            new Rect2(slot % 14 * 168, slot / 14 * 112, 168, 112));
    }

    public void Dispose() => _atlas.Dispose();
}
