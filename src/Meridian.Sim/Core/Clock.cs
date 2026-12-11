namespace Meridian.Sim.Core;

/// <summary>What happened when the clock advanced one day.</summary>
[Flags]
public enum PulseKind
{
    Daily = 1,
    Monthly = 2,
    Yearly = 4,
}

/// <summary>
/// The game calendar. One tick = one day. A monthly pulse fires when the date enters the 1st of a month,
/// and a yearly pulse when it enters 1 January. Hourly sub-steps (for combat, air and naval engagements)
/// run inside a day via <see cref="RunSubSteps"/>; they never move the date.
/// </summary>
public sealed class Clock
{
    public GameDate StartDate { get; set; }
    public GameDate EndDate { get; set; }
    public GameDate Date { get; set; }
    public int HoursPerDay { get; set; } = 24;

    /// <summary>Hour of the current sub-step (0..HoursPerDay-1), or -1 outside sub-steps. Not saved: always -1 between ticks.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int CurrentHour { get; private set; } = -1;

    public long DaysElapsed { get; set; }
    public long MonthlyPulses { get; set; }
    public long YearlyPulses { get; set; }
    public long SubStepsRun { get; set; }

    public Clock() { }

    public Clock(GameDate start, GameDate end, int hoursPerDay)
    {
        if (end <= start) throw new ArgumentException($"End date {end} must be after start date {start}.");
        if (hoursPerDay < 1) throw new ArgumentOutOfRangeException(nameof(hoursPerDay));
        StartDate = start;
        EndDate = end;
        Date = start;
        HoursPerDay = hoursPerDay;
    }

    public bool IsFinished => Date >= EndDate;

    /// <summary>Moves the date forward one day and reports which pulses the new date triggers.</summary>
    public PulseKind AdvanceDay()
    {
        if (IsFinished) throw new InvalidOperationException($"The campaign ended on {EndDate}.");
        Date = Date.AddDays(1);
        DaysElapsed++;
        var pulses = PulseKind.Daily;
        Date.Decompose(out _, out int month, out int day);
        if (day == 1)
        {
            pulses |= PulseKind.Monthly;
            MonthlyPulses++;
            if (month == 1)
            {
                pulses |= PulseKind.Yearly;
                YearlyPulses++;
            }
        }
        return pulses;
    }

    /// <summary>
    /// Runs <paramref name="perHour"/> once for each hour of the current day (0..HoursPerDay-1).
    /// Systems call this only while they have active engagements.
    /// </summary>
    public void RunSubSteps(Action<int> perHour)
    {
        if (CurrentHour != -1) throw new InvalidOperationException("Sub-steps cannot be nested.");
        try
        {
            for (int h = 0; h < HoursPerDay; h++)
            {
                CurrentHour = h;
                perHour(h);
                SubStepsRun++;
            }
        }
        finally
        {
            CurrentHour = -1;
        }
    }
}
