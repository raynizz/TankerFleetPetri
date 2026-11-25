using PetriSim;

namespace TankerFleet;

/// <summary>Запуск прогонів імітаційної моделі.</summary>
public static class Experiment
{
    /// <summary>
    /// Найбільша кількість спроб одного прогону. Якщо всі вони припинились через від'ємну затримку,
    /// параметри моделі некоректні, і помилка передається далі.
    /// </summary>
    public const int MaxAttempts = 50;

    private static long _completedRuns;
    private static long _abortedRuns;

    /// <summary>Кількість прогонів, що завершилися нормально.</summary>
    public static long CompletedRuns => Interlocked.Read(ref _completedRuns);

    /// <summary>Кількість прогонів, припинених через від'ємну затримку й замінених іншими.</summary>
    public static long AbortedRuns => Interlocked.Read(ref _abortedRuns);

    /// <summary>
    /// Виконує прогін. Якщо імітацію припинено через від'ємну затримку, результати прогону
    /// відкидаються, а прогін повторюється з іншим початковим значенням генератора.
    /// </summary>
    public static T WithRestarts<T>(int seed, Func<int, T> run)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                T result = run(SeedFor(seed, attempt));
                Interlocked.Increment(ref _completedRuns);
                return result;
            }
            catch (NegativeDelayException) when (attempt + 1 < MaxAttempts)
            {
                Interlocked.Increment(ref _abortedRuns);
            }
        }
    }

    /// <summary>Початкове значення генератора для повторної спроби; перша спроба використовує задане.</summary>
    public static int SeedFor(int seed, int attempt) => unchecked(seed + attempt * 1_000_003);

    /// <summary>Один прогін: перехідний період, скидання статистики, спостереження.</summary>
    public static RunResult Run(ModelParameters parameters, RunSettings settings, int seed) =>
        Run(parameters, settings, seed, out _);

    public static RunResult Run(ModelParameters parameters, RunSettings settings, int seed,
        out TankerFleetModel model)
    {
        (RunResult result, TankerFleetModel finished) =
            WithRestarts(seed, s => RunOnce(parameters, settings, s));
        model = finished;
        return result;
    }

    private static (RunResult, TankerFleetModel) RunOnce(ModelParameters parameters, RunSettings settings,
        int seed)
    {
        var model = new TankerFleetModel(parameters, seed);
        if (settings.WarmUpHours > 0)
        {
            model.Run(settings.WarmUpHours);
            model.ResetStatistics();
        }

        long refinedBefore = model.Refined.Tokens;
        long unloadedBefore = model.Departure.Entries;
        if (settings.SampleStepHours > 0) model.EnableSampling(settings.SampleStepHours);

        model.Run(settings.WarmUpHours + settings.ObservationHours);
        RunResult result =
            RunResult.From(model, parameters, settings.ObservationHours, refinedBefore, unloadedBefore);
        return (result, model);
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
