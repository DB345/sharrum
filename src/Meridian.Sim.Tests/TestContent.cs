using Meridian.Sim.Content;

namespace Meridian.Sim.Tests;

/// <summary>Finds the repository's content/ folder and creates scratch copies for negative tests.</summary>
public static class TestContent
{
    public static string ContentDir { get; } = FindContentDir();

    private static readonly Lazy<ContentDatabase> Real = new(() => ContentLoader.Load(ContentDir));

    public static ContentDatabase Load() => Real.Value;

    private static string FindContentDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var c = Path.Combine(dir.FullName, "content");
            if (File.Exists(Path.Combine(c, "defines.json"))) return c;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not find content/ above the test binaries.");
    }

    /// <summary>Copies the real content to a temp folder so a test can break it.</summary>
    public static string CopyToTemp()
    {
        var dst = Path.Combine(Path.GetTempPath(), "meridian-test-" + Guid.NewGuid().ToString("N"));
        foreach (var file in Directory.GetFiles(ContentDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(ContentDir, file);
            var target = Path.Combine(dst, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        return dst;
    }
}
