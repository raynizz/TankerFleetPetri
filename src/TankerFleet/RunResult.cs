using PetriSim;

namespace TankerFleet;

/// <summary>Середнє, середнє квадратичне відхилення, мінімум і максимум величини.</summary>
public readonly record struct Summary(double Mean, double StdDev, double Min, double Max, int Count = 0)
{
    public static Summary Of(TimeWeightedStat stat) => new(stat.Mean, stat.StdDev, stat.Min, stat.Max);
    public static Summary Of(SampleStat stat) => new(stat.Mean, stat.StdDev, stat.Min, stat.Max, stat.Count);
}

/// <summary>Умови проведення одного прогону, год.</summary>
/// <param name="WarmUpHours">Тривалість перехідного періоду, статистика якого відкидається.</param>
/// <param name="ObservationHours">Тривалість спостереження після перехідного періоду.</param>
/// <param name="SampleStepHours">Крок фіксації стану сховища й черги; 0 – не фіксувати.</param>
public sealed record RunSettings(double WarmUpHours, double ObservationHours, double SampleStepHours = 0);

/// <summary>Вихідні характеристики моделі за результатами одного прогону.</summary>
public sealed record RunResult
{
    /// <summary>Частка часу, коли розвантажувальний док зайнятий танкером.</summary>
    public required double BerthUtilization { get; init; }

    /// <summary>Частка часу, коли нафта фактично перекачується з танкера.</summary>
    public required double PumpingShare { get; init; }

    /// <summary>Кількість танкерів, що навантажуються одночасно.</summary>
    public required Summary LoadingTankers { get; init; }

    /// <summary>Частка часу, коли навантажується хоча б один танкер.</summary>
    public required double LoadingBusyShare { get; init; }

    /// <summary>Частка часу, протягом якого очисна установка постачається нафтою.</summary>
    public required double RefinerySupplyShare { get; init; }

    /// <summary>Тривалість періодів безперервного постачання установки, год.</summary>
    public required Summary SupplyPeriods { get; init; }

    /// <summary>Тривалість простоїв установки, год.</summary>
    public required Summary SupplyOutages { get; init; }

    /// <summary>Об'єм нафти в сховищі, тб.</summary>
    public required Summary StorageVolume { get; init; }

    /// <summary>Час повного рейсу танкера, год.</summary>
    public required Summary RoundTripTime { get; init; }

    /// <summary>Час очікування танкера в черзі на розвантаження, год.</summary>
    public required Summary WaitingTime { get; init; }

    /// <summary>Час перебування танкера біля розвантажувального причалу, год.</summary>
    public required Summary BerthTime { get; init; }

    /// <summary>Кількість танкерів, що очікують розвантаження.</summary>
    public required Summary QueueLength { get; init; }

    /// <summary>Обсяг нафти, переданої на очищення, тб/добу.</summary>
    public required double ThroughputTbPerDay { get; init; }

    /// <summary>Кількість розвантажених танкерів.</summary>
    public required long TankersUnloaded { get; init; }

    public static RunResult From(TankerFleetModel model, ModelParameters p, double observationHours,
        long refinedBefore, long unloadedBefore) => new()
    {
        BerthUtilization = model.BerthOccupied.Stat.Mean,
        PumpingShare = model.Pumping.Stat.Mean,
        LoadingTankers = Summary.Of(model.Loading.Stat),
        LoadingBusyShare = model.LoadingBusy.Stat.Mean,
        RefinerySupplyShare = model.Refining.Stat.Mean,
        SupplyPeriods = Summary.Of(model.SupplyPeriods),
        SupplyOutages = Summary.Of(model.SupplyOutages),
        StorageVolume = Summary.Of(model.StorageVolume.Stat),
        RoundTripTime = Summary.Of(model.RoundTripTime),
        WaitingTime = Summary.Of(model.WaitingTime),
        BerthTime = Summary.Of(model.BerthTime),
        QueueLength = Summary.Of(model.UnloadQueue.Stat),
        ThroughputTbPerDay = (model.Refined.Tokens - refinedBefore) * p.PortionTb
                             / (observationHours / ModelParameters.HoursPerDay),
        TankersUnloaded = model.Departure.Entries - unloadedBefore,
    };
}
