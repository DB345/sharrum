using Meridian.Sim.Core;

namespace Meridian.Sim.Tests;

public class ClockTests
{
    [Fact]
    public void FullCampaignHasCorrectDaysAndPulses()
    {
        var clock = new Clock(new GameDate(1999, 1, 1), new GameDate(2200, 1, 1), 24);
        long days = 0, months = 0, years = 0, leapDays = 0;
        while (!clock.IsFinished)
        {
            var p = clock.AdvanceDay();
            days++;
            if ((p & PulseKind.Monthly) != 0) { months++; Assert.Equal(1, clock.Date.Day); }
            if ((p & PulseKind.Yearly) != 0) { years++; Assert.Equal(1, clock.Date.Month); }
            if (clock.Date.Month == 2 && clock.Date.Day == 29) leapDays++;
        }
        long expectedDays = new DateOnly(2200, 1, 1).DayNumber - new DateOnly(1999, 1, 1).DayNumber;
        Assert.Equal(expectedDays, days);
        Assert.Equal(201 * 12, months);
        Assert.Equal(201, years);
        // Leap years 2000..2196 step 4 = 50, minus 2100 = 49.
        Assert.Equal(49, leapDays);
        Assert.Equal(new GameDate(2200, 1, 1), clock.Date);
        Assert.Equal(days, clock.DaysElapsed);
        Assert.Throws<InvalidOperationException>(() => clock.AdvanceDay());
    }

    [Fact]
    public void LeapDayTransitions()
    {
        var clock = new Clock(new GameDate(2000, 2, 28), new GameDate(2200, 1, 1), 24);
        clock.AdvanceDay();
        Assert.Equal(new GameDate(2000, 2, 29), clock.Date);
        var p = clock.AdvanceDay();
        Assert.Equal(new GameDate(2000, 3, 1), clock.Date);
        Assert.Equal(PulseKind.Daily | PulseKind.Monthly, p);

        var c2 = new Clock(new GameDate(2100, 2, 28), new GameDate(2200, 1, 1), 24);
        c2.AdvanceDay();
        Assert.Equal(new GameDate(2100, 3, 1), c2.Date);
    }

    [Fact]
    public void YearlyPulseIncludesMonthly()
    {
        var clock = new Clock(new GameDate(1999, 12, 31), new GameDate(2200, 1, 1), 24);
        Assert.Equal(PulseKind.Daily | PulseKind.Monthly | PulseKind.Yearly, clock.AdvanceDay());
        Assert.Equal(PulseKind.Daily, clock.AdvanceDay());
    }

    [Fact]
    public void SubStepsRunEveryHourWithoutMovingTheDate()
    {
        var clock = new Clock(new GameDate(1999, 1, 1), new GameDate(2200, 1, 1), 24);
        var hours = new List<int>();
        clock.RunSubSteps(h =>
        {
            Assert.Equal(h, clock.CurrentHour);
            hours.Add(h);
        });
        Assert.Equal(Enumerable.Range(0, 24), hours);
        Assert.Equal(-1, clock.CurrentHour);
        Assert.Equal(new GameDate(1999, 1, 1), clock.Date);
        Assert.Throws<InvalidOperationException>(() => clock.RunSubSteps(_ => clock.RunSubSteps(_ => { })));
        Assert.Equal(-1, clock.CurrentHour);
    }

    [Fact]
    public void RejectsBadRange()
    {
        Assert.Throws<ArgumentException>(() => new Clock(new GameDate(2000, 1, 1), new GameDate(1999, 1, 1), 24));
    }
}
