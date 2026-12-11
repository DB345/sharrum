using Meridian.Sim.Core;

namespace Meridian.Sim.Tests;

public class GameDateTests
{
    [Fact]
    public void MatchesSystemCalendarEveryDayOfTheCampaign()
    {
        var expected = new DateOnly(1999, 1, 1);
        var date = new GameDate(1999, 1, 1);
        while (date <= new GameDate(2200, 1, 1))
        {
            Assert.Equal(expected.Year, date.Year);
            Assert.Equal(expected.Month, date.Month);
            Assert.Equal(expected.Day, date.Day);
            Assert.Equal(expected.DayNumber, date.DayNumber);
            date = date.AddDays(1);
            expected = expected.AddDays(1);
        }
    }

    [Theory]
    [InlineData(1999, false)]
    [InlineData(2000, true)]  // divisible by 400
    [InlineData(2004, true)]
    [InlineData(2100, false)] // divisible by 100, not 400
    [InlineData(2196, true)]
    public void LeapYears(int year, bool leap)
    {
        Assert.Equal(leap, GameDate.IsLeapYear(year));
        Assert.Equal(leap ? 29 : 28, GameDate.DaysInMonth(year, 2));
    }

    [Fact]
    public void ParseAndFormatRoundTrip()
    {
        var d = GameDate.Parse("2000-02-29");
        Assert.Equal("2000-02-29", d.ToString());
        Assert.False(GameDate.TryParse("2100-02-29", out _));
        Assert.False(GameDate.TryParse("1999-13-01", out _));
        Assert.False(GameDate.TryParse("not a date", out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GameDate(2100, 2, 29));
    }

    [Fact]
    public void Ordering()
    {
        Assert.True(new GameDate(1999, 12, 31) < new GameDate(2000, 1, 1));
        Assert.Equal(366, new GameDate(2000, 1, 1).DaysUntil(new GameDate(2001, 1, 1)));
    }
}
