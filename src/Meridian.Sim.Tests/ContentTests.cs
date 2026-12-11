using Meridian.Sim.Content;

namespace Meridian.Sim.Tests;

public class ContentTests
{
    [Fact]
    public void RealContentLoads()
    {
        var c = TestContent.Load();
        Assert.Equal(24, c.Defines.GetInt("time.hours_per_day"));
        Assert.Equal("1999-01-01", c.Defines.GetDate("time.start_date").ToString());
        Assert.Equal("2200-01-01", c.Defines.GetDate("time.end_date").ToString());
        Assert.Equal(64, c.ContentHash.Length);
    }

    [Fact]
    public void MissingDefineGivesAClearError()
    {
        var ex = Assert.Throws<KeyNotFoundException>(() => TestContent.Load().Defines.GetDouble("time.no_such_key"));
        Assert.Contains("time.hours_per_day", ex.Message);
    }

    private static ContentValidationException LoadBroken(Action<string> breakIt)
    {
        var dir = TestContent.CopyToTemp();
        try
        {
            breakIt(dir);
            return Assert.Throws<ContentValidationException>(() => ContentLoader.Load(dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    private static void EditDefines(string dir, Func<string, string> edit)
    {
        var p = Path.Combine(dir, "defines.json");
        File.WriteAllText(p, edit(File.ReadAllText(p)));
    }

    [Fact]
    public void RejectsInvalidJsonWithLineNumber()
    {
        var ex = LoadBroken(d => EditDefines(d, s => s.Replace("\"hours_per_day\": 24", "\"hours_per_day\": 24,,")));
        var err = Assert.Single(ex.Errors);
        Assert.Equal("defines.json", err.File);
        Assert.StartsWith("line ", err.Location);
        Assert.Contains("Invalid JSON", err.Message);
    }

    [Fact]
    public void RejectsWrongType()
    {
        var ex = LoadBroken(d => EditDefines(d, s => s.Replace("\"hours_per_day\": 24", "\"hours_per_day\": \"lots\"")));
        Assert.Contains(ex.Errors, e => e.Location == "/time/hours_per_day");
    }

    [Fact]
    public void RejectsOutOfRangeValue()
    {
        var ex = LoadBroken(d => EditDefines(d, s => s.Replace("\"hours_per_day\": 24", "\"hours_per_day\": 0")));
        Assert.Contains(ex.Errors, e => e.Location == "/time/hours_per_day");
    }

    [Fact]
    public void RejectsUnknownKeysSoTyposAreCaught()
    {
        var ex = LoadBroken(d => EditDefines(d, s => s.Replace("\"hours_per_day\": 24", "\"hours_per_day\": 24, \"hours_per_dya\": 3")));
        Assert.Contains(ex.Errors, e => e.Message.Contains("hours_per_dya") || e.Location.Contains("hours_per_dya"));
    }

    [Fact]
    public void RejectsMissingRequiredKey()
    {
        var ex = LoadBroken(d => EditDefines(d, s => s.Replace("\"hours_per_day\": 24", "\"x_unused\": 1").Replace("\"start_date\"", "\"x_start\"")));
        Assert.NotEmpty(ex.Errors);
        Assert.All(ex.Errors, e => Assert.Equal("defines.json", e.File));
    }

    [Fact]
    public void RejectsEndBeforeStart()
    {
        var ex = LoadBroken(d => EditDefines(d, s => s.Replace("\"end_date\": \"2200-01-01\"", "\"end_date\": \"1990-01-01\"")));
        Assert.Contains(ex.Errors, e => e.Message.Contains("must be after"));
    }

    [Fact]
    public void RejectsContentFileWithoutSchema()
    {
        var ex = LoadBroken(d => File.WriteAllText(Path.Combine(d, "mystery.json"), "{}"));
        Assert.Contains(ex.Errors, e => e.File == "mystery.json" && e.Message.Contains("No schema"));
    }

    [Fact]
    public void RejectsMissingDefines()
    {
        var ex = LoadBroken(d => File.Delete(Path.Combine(d, "defines.json")));
        Assert.Contains(ex.Errors, e => e.File == "defines.json" && e.Message.Contains("missing"));
    }

    [Fact]
    public void ReportsAllErrorsAtOnce()
    {
        var ex = LoadBroken(d =>
        {
            EditDefines(d, s => s.Replace("\"hours_per_day\": 24", "\"hours_per_day\": -3").Replace("\"tolerance\": 0.2", "\"tolerance\": 5"));
            File.WriteAllText(Path.Combine(d, "other.json"), "{}");
        });
        Assert.True(ex.Errors.Count >= 3, ex.Message);
        Assert.Contains("defines.json", ex.Message);
    }
}
