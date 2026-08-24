using GmailTrashCleaner.Services;
using Xunit;

namespace GmailTrashCleaner.Tests;

public class SpeedEtaCalculatorTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NoSamples_SpeedIsNull()
    {
        var calc = new SpeedEtaCalculator(TimeSpan.FromMinutes(10));

        Assert.Null(calc.GetSpeedPerMinute());
    }

    [Fact]
    public void SingleSample_SpeedIsNull()
    {
        var calc = new SpeedEtaCalculator(TimeSpan.FromMinutes(10));
        calc.AddSample(T0, 0);

        Assert.Null(calc.GetSpeedPerMinute());
    }

    [Fact]
    public void TwoSamples_ComputesSpeedPerMinute()
    {
        var calc = new SpeedEtaCalculator(TimeSpan.FromMinutes(10));
        calc.AddSample(T0, 0);
        calc.AddSample(T0.AddMinutes(2), 1200);

        Assert.Equal(600, calc.GetSpeedPerMinute()!.Value, precision: 6);
    }

    [Fact]
    public void Eta_ComputedFromSpeed()
    {
        var calc = new SpeedEtaCalculator(TimeSpan.FromMinutes(10));
        calc.AddSample(T0, 0);
        calc.AddSample(T0.AddMinutes(1), 600);

        var eta = calc.GetEta(6000);

        Assert.NotNull(eta);
        Assert.Equal(10, eta!.Value.TotalMinutes, precision: 6);
    }

    [Fact]
    public void Eta_ZeroRemaining_ReturnsZero()
    {
        var calc = new SpeedEtaCalculator(TimeSpan.FromMinutes(10));

        Assert.Equal(TimeSpan.Zero, calc.GetEta(0));
    }

    [Fact]
    public void Eta_NullWhenSpeedIsZero()
    {
        var calc = new SpeedEtaCalculator(TimeSpan.FromMinutes(10));
        calc.AddSample(T0, 500);
        calc.AddSample(T0.AddMinutes(5), 500);

        Assert.Null(calc.GetEta(1000));
    }

    [Fact]
    public void OldSamples_PrunedByWindow()
    {
        var calc = new SpeedEtaCalculator(TimeSpan.FromMinutes(10));

        // 30 минут по 100 писем в минуту; окно должно оставить только последние ~10 минут.
        for (var minute = 0; minute <= 30; minute++)
        {
            calc.AddSample(T0.AddMinutes(minute), minute * 100L);
        }

        Assert.Equal(100, calc.GetSpeedPerMinute()!.Value, precision: 6);
    }

    [Fact]
    public void IdleTail_DropsSpeedToZero()
    {
        var calc = new SpeedEtaCalculator(TimeSpan.FromMinutes(10));
        calc.AddSample(T0, 0);
        calc.AddSample(T0.AddMinutes(1), 1000);
        calc.AddSample(T0.AddMinutes(30), 1000);

        Assert.Equal(0, calc.GetSpeedPerMinute()!.Value, precision: 6);
    }

    [Fact]
    public void Reset_ClearsSamples()
    {
        var calc = new SpeedEtaCalculator(TimeSpan.FromMinutes(10));
        calc.AddSample(T0, 0);
        calc.AddSample(T0.AddMinutes(1), 600);

        calc.Reset();

        Assert.Null(calc.GetSpeedPerMinute());
    }
}
