namespace TankerFleet.Tests;

public class TankerFleetModelTests
{
    private const double Day = ModelParameters.HoursPerDay;

    [Fact]
    public void TankersAndStorageVolumeAreConserved()
    {
        var parameters = new ModelParameters();
        Experiment.WithRestarts(5, seed =>
        {
            var model = new TankerFleetModel(parameters, seed);
            for (int day = 1; day <= 400; day++)
            {
                model.Run(day * Day + 0.05);
                Assert.Equal(parameters.FleetSize, model.TankersInNet);
                Assert.Equal(parameters.StorageCapacityPortions, model.Storage.Tokens + model.FreeVolume.Tokens);
                Assert.InRange(model.Storage.Tokens, 0, parameters.StorageCapacityPortions);
            }

            return true;
        });
    }

    /// <summary>
    /// Прогін, припинений через від'ємний час рейсу, замінюється прогоном з іншим початковим
    /// значенням генератора, і результат усе одно отримується.
    /// </summary>
    [Fact]
    public void AbortedRunIsReplacedByAnotherSeed()
    {
        var parameters = new ModelParameters { LoadedTripSigmaDays = 4 };
        var settings = new RunSettings(WarmUpHours: 0, ObservationHours: 10 * Day);
        long abortedBefore = Experiment.AbortedRuns;

        RunResult[] results = Experiment.Replicate(parameters, settings, runs: 20, baseSeed: 40);

        Assert.Equal(20, results.Length);
        Assert.All(results, r => Assert.True(r.TankersUnloaded > 0));
        Assert.True(Experiment.AbortedRuns > abortedBefore);
    }

    [Fact]
    public void DockIsOpenOnlyBetweenSixAndMidnight()
    {
        var model = new TankerFleetModel(new ModelParameters(), seed: 5);
        model.Run(3 * Day + 5.9);
        Assert.Equal(0, model.DockOpen.Tokens);
        model.Run(3 * Day + 6.1);
        Assert.Equal(1, model.DockOpen.Tokens);
        model.Run(3 * Day + 23.9);
        Assert.Equal(1, model.DockOpen.Tokens);
        model.Run(4 * Day + 0.1);
        Assert.Equal(0, model.DockOpen.Tokens);
    }

    [Fact]
    public void FirstTankersArriveForLoadingEveryHalfDay()
    {
        var model = new TankerFleetModel(new ModelParameters(), seed: 5);
        model.Run(0.1);
        Assert.Equal(1, model.Loading.ActiveChannels);
        model.Run(24.1);
        Assert.Equal(3, model.Loading.ActiveChannels);
        model.Run(60.1);
        Assert.Equal(6, model.Loading.ActiveChannels);
    }

    /// <summary>Баланс потоків: за час рейсу кожен танкер доставляє 142,5 тб.</summary>
    [Fact]
    public void RoundTripTimeAgreesWithFlowBalance()
    {
        var parameters = new ModelParameters();
        var settings = new RunSettings(WarmUpHours: 100 * Day, ObservationHours: 3000 * Day);
        RunResult result = Experiment.Run(parameters, settings, seed: 9);

        double expected = parameters.FleetSize * 142.5 / result.ThroughputTbPerDay * Day;
        Assert.InRange(result.RoundTripTime.Mean, 0.99 * expected, 1.01 * expected);
        Assert.True(result.ThroughputTbPerDay <= parameters.RefineRateTbPerDay + 1e-9);
    }

    /// <summary>Малий флот не утворює черги: тривалість рейсу визначається лише операціями.</summary>
    [Fact]
    public void SmallFleetCycleMatchesAnalyticalEstimate()
    {
        var parameters = new ModelParameters { FleetSize = 5 };
        var settings = new RunSettings(WarmUpHours: 100 * Day, ObservationHours: 5000 * Day);
        RunResult result = Experiment.Run(parameters, settings, seed: 9);

        // 72 + 120 + 96 год операцій і 15 год біля причалу з урахуванням нічної перерви
        Assert.InRange(result.RoundTripTime.Mean - result.WaitingTime.Mean, 300, 306);
        Assert.InRange(result.BerthTime.Mean, 14.5, 15.5);
    }
}
