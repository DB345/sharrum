using System.IO;
using System.IO.Compression;
using Godot;

namespace Meridian.Client;

/// <summary>Triangles for one province or sea zone, in map units.</summary>
public sealed class MeshPart
{
    public int Id;
    public Vector2[] Vertices = System.Array.Empty<Vector2>();
    public int[] Indices = System.Array.Empty<int>();
    public Rect2 Bounds;
}

/// <summary>A border polyline between province A and province B (B = 0 for a coastline).</summary>
public sealed class BorderLine
{
    public int A, B;
    public Vector2[] Points = System.Array.Empty<Vector2>();
}

/// <summary>
/// Render geometry produced by tools/MapBuilder (content/map_geometry.bin.gz): projected (Miller) province
/// and sea-zone triangles, border polylines and the Antarctic wasteland. Presentation data only.
/// </summary>
public sealed class MapGeometry
{
    public float Width, Height, LatTop, LatBottom;
    public MeshPart[] Provinces = System.Array.Empty<MeshPart>();
    public MeshPart[] SeaZones = System.Array.Empty<MeshPart>();
    public BorderLine[] Borders = System.Array.Empty<BorderLine>();
    public MeshPart Wasteland = new();

    public static MapGeometry Load(string path)
    {
        using var fs = File.OpenRead(path);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var ms = new MemoryStream();
        gz.CopyTo(ms);
        ms.Position = 0;
        using var r = new BinaryReader(ms);
        if (new string(r.ReadChars(4)) != "MGEO") throw new InvalidDataException("Not a map geometry file.");
        int version = r.ReadInt32();
        if (version != 1) throw new InvalidDataException($"Unsupported map geometry version {version}.");
        var g = new MapGeometry { Width = r.ReadSingle(), Height = r.ReadSingle(), LatTop = r.ReadSingle(), LatBottom = r.ReadSingle() };
        g.Provinces = ReadParts(r);
        g.SeaZones = ReadParts(r);
        int nb = r.ReadInt32();
        g.Borders = new BorderLine[nb];
        for (int i = 0; i < nb; i++)
        {
            var b = new BorderLine { A = r.ReadInt32(), B = r.ReadInt32() };
            int n = r.ReadInt32();
            b.Points = new Vector2[n];
            for (int k = 0; k < n; k++) b.Points[k] = new Vector2(r.ReadSingle(), r.ReadSingle());
            g.Borders[i] = b;
        }
        g.Wasteland = ReadMesh(r, 0);
        return g;
    }

    private static MeshPart[] ReadParts(BinaryReader r)
    {
        int n = r.ReadInt32();
        var parts = new MeshPart[n];
        for (int i = 0; i < n; i++) parts[i] = ReadMesh(r, r.ReadInt32());
        return parts;
    }

    private static MeshPart ReadMesh(BinaryReader r, int id)
    {
        var m = new MeshPart { Id = id };
        int nv = r.ReadInt32();
        m.Vertices = new Vector2[nv];
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int k = 0; k < nv; k++)
        {
            var v = new Vector2(r.ReadSingle(), r.ReadSingle());
            m.Vertices[k] = v;
            minX = Mathf.Min(minX, v.X); minY = Mathf.Min(minY, v.Y);
            maxX = Mathf.Max(maxX, v.X); maxY = Mathf.Max(maxY, v.Y);
        }
        int ni = r.ReadInt32();
        m.Indices = new int[ni];
        for (int k = 0; k < ni; k++) m.Indices[k] = (int)r.ReadUInt32();
        m.Bounds = nv > 0 ? new Rect2(minX, minY, maxX - minX, maxY - minY) : new Rect2();
        return m;
    }

    /// <summary>Miller projection of a lon/lat point into map units (matches the builder).</summary>
    public Vector2 Project(double lon, double lat)
    {
        static double Miller(double la) => 1.25 * Mathf.Log(Mathf.Tan(Mathf.Pi / 4 + 0.4 * Mathf.DegToRad(Mathf.Clamp(la, -89, 89))));
        double scale = Width / (2 * Mathf.Pi);
        double top = Miller(LatTop);
        return new Vector2((float)((lon + 180.0) / 360.0 * Width), (float)((top - Miller(lat)) * scale));
    }
}
