namespace TankerFleet;

/// <summary>Запуск прогонів імітаційної моделі.</summary>
public static class Experiment
{
    /// <summary>Один прогін: перехідний період, скидання статистики, спостереження.</summary>
    public static RunResult Run(ModelParameters parameters, RunSettings settings, int seed) =>
        Run(parameters, settings, seed, out _);

    public static RunResult Run(ModelParameters parameters, RunSettings settings, int seed,
        out TankerFleetModel model)
    {
        model = new TankerFleetModel(parameters, seed);
        if (settings.WarmUpHours > 0)
        {
            model.Run(settings.WarmUpHours);
            model.ResetStatistics();
        }

        long refinedBefore = model.Refined.Tokens;
        long unloadedBefore = model.Departure.Entries;
        if (settings.SampleStepHours > 0) model.EnableSampling(settings.SampleStepHours);

        model.Run(settings.WarmUpHours + settings.ObservationHours);
        return RunResult.From(model, parameters, settings.ObservationHours, refinedBefore, unloadedBefore);
    }

    /// <summary>Серія незалежних прогонів з різними початковими значеннями генератора.</summary>
    public static RunResult[] Replicate(ModelParameters parameters, RunSettings settings, int runs,
        int baseSeed = 1)
    {
        var results = new RunResult[runs];
        Parallel.For(0, runs, i => results[i] = Run(parameters, settings, baseSeed + i));
        return results;
    }
}
