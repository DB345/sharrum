using Meridian.Sim.Finance;

namespace Meridian.Sim.Tests;

/// <summary>
/// Alpha 6.8: Alpha 6.6 observer runs showed up to 155 nations "in recession" in single months that recovered the next. The cause was
/// one-month world input shortages (a rare-earths allocation gap stopping US chip lines, cascading into every line that uses chips)
/// meeting a business-cycle classifier with no persistence. A recession now needs consecutive months below trend and falling.
/// </summary>
public class RecessionTests
{
    [Fact]
    public void AOneMonthDipIsNotARecessionButASustainedSlideIs()
    {
        var r = FinanceCatalog.For(TestContent.Load()).Rules;
        Assert.True(r.RecessionMonths >= 2);
        var f = new NationFinance { Phase = Cycle.Expansion, Gap = r.RecessionGap - 0.01, LastGap = 0, Target = 0.02, Inflation = 0.02 };
        // First month below trend and falling: not yet a recession.
        Assert.NotEqual(Cycle.Recession, FinanceSystem.CyclePhase(r, f, gdp: 97, priorOutput: 100));
        f.Phase = Cycle.Expansion;
        // A rebound resets the count.
        f.LastGap = f.Gap; f.Gap = 0.0;
        Assert.Equal(Cycle.Expansion, FinanceSystem.CyclePhase(r, f, gdp: 101, priorOutput: 97));
        Assert.Equal(0, f.Slump);
        // Consecutive months of decline make a recession.
        int phase = Cycle.Expansion;
        f.Gap = r.RecessionGap;
        for (int m = 0; m < r.RecessionMonths; m++)
        {
            f.LastGap = f.Gap; f.Gap -= 0.02;
            phase = FinanceSystem.CyclePhase(r, f, gdp: 95 - m, priorOutput: 96 - m);
            f.Phase = phase;
        }
        Assert.Equal(Cycle.Recession, phase);
    }
}
