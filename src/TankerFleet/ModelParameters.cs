namespace TankerFleet;

/// <summary>
/// Вхідні змінні та параметри моделі. Одиниця модельного часу – година,
/// одиниця об'єму – тисяча барелів (тб).
/// </summary>
public sealed record ModelParameters
{
    public const double HoursPerDay = 24.0;

    /// <summary>Кількість танкерів у флоті.</summary>
    public int FleetSize { get; init; } = 15;

    /// <summary>Об'єм порції нафти, якій відповідає один маркер, тб.</summary>
    public double PortionTb { get; init; } = 0.25;

    /// <summary>Номінальна вантажність танкера, тб.</summary>
    public double TankerCapacityTb { get; init; } = 150;

    /// <summary>Залишок у танкері, за якого розвантаження вважається завершеним, тб.</summary>
    public double ResidualTb { get; init; } = 7.5;

    /// <summary>Місткість сховища, тб.</summary>
    public double StorageCapacityTb { get; init; } = 200;

    /// <summary>Частка місткості, до якої має знизитись рівень, щоб розвантаження відновилось.</summary>
    public double ResumeIntakeShare { get; init; } = 0.8;

    /// <summary>Рівень, за якого постачання очисної установки припиняється, тб.</summary>
    public double StopSupplyTb { get; init; } = 5;

    /// <summary>Рівень, за якого постачання очисної установки відновлюється, тб.</summary>
    public double ResumeSupplyTb { get; init; } = 50;

    /// <summary>Початкове заповнення сховища як частка його місткості.</summary>
    public double InitialStorageShare { get; init; } = 0.5;

    /// <summary>Швидкість розвантаження танкера, тб/добу.</summary>
    public double UnloadRateTbPerDay { get; init; } = 300;

    /// <summary>Швидкість постачання очисної установки, тб/добу.</summary>
    public double RefineRateTbPerDay { get; init; } = 150;

    /// <summary>Година відкриття розвантажувального доку (модельний час 0 відповідає 00:00).</summary>
    public double DockOpensAtHour { get; init; } = 6;

    /// <summary>Тривалість роботи доку протягом доби, год; 24 – цілодобова робота.</summary>
    public double DockWorkingHours { get; init; } = 18;

    /// <summary>Межі рівномірно розподіленого часу навантаження, діб.</summary>
    public double LoadingMinDays { get; init; } = 2.9;
    public double LoadingMaxDays { get; init; } = 3.1;

    /// <summary>Час у дорозі завантаженого танкера: середнє та відхилення, діб.</summary>
    public double LoadedTripMeanDays { get; init; } = 5.0;
    public double LoadedTripSigmaDays { get; init; } = 1.5;

    /// <summary>Час у дорозі порожнього танкера: середнє та відхилення, діб.</summary>
    public double EmptyTripMeanDays { get; init; } = 4.0;
    public double EmptyTripSigmaDays { get; init; } = 1.0;

    /// <summary>Інтервал між початковими прибуттями танкерів під навантаження, діб.</summary>
    public double InitialArrivalIntervalDays { get; init; } = 0.5;

    // ---- похідні величини в одиницях моделі (години, порції) ----

    public int PayloadPortions => ToPortions(TankerCapacityTb - ResidualTb);
    public int StorageCapacityPortions => ToPortions(StorageCapacityTb);
    public int ResumeIntakeFreePortions => ToPortions(StorageCapacityTb * (1 - ResumeIntakeShare));
    public int StopSupplyPortions => ToPortions(StopSupplyTb);
    public int ResumeSupplyPortions => ToPortions(ResumeSupplyTb);
    public int InitialStoragePortions => ToPortions(StorageCapacityTb * InitialStorageShare);

    /// <summary>Час перекачування однієї порції з танкера, год.</summary>
    public double UnloadPortionHours => PortionTb / UnloadRateTbPerDay * HoursPerDay;

    /// <summary>Час споживання однієї порції очисною установкою, год.</summary>
    public double RefinePortionHours => PortionTb / RefineRateTbPerDay * HoursPerDay;

    public bool DockWorksAroundTheClock => DockWorkingHours >= HoursPerDay;

    private int ToPortions(double volumeTb)
    {
        double portions = volumeTb / PortionTb;
        int rounded = (int)Math.Round(portions);
        if (Math.Abs(portions - rounded) > 1e-9)
            throw new ArgumentException($"Об'єм {volumeTb} тб не кратний порції {PortionTb} тб.");
        return rounded;
    }
}
