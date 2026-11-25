namespace TankerFleet;

public static partial class Reports
{
    /// <summary>Умови одного експерименту, визначені дослідженням перехідного періоду.</summary>
    public static readonly RunSettings Standard = new(WarmUpHours: 14_000, ObservationHours: 24_000);

    /// <summary>Кількість прогонів, визначена командою <c>runs</c>.</summary>
    public const int StandardRuns = 26;

    private const double Beta = 0.95;

    /// <summary>Визначення кількості прогонів за наслідком нерівності Чебишева.</summary>
    public static void RunCount(string outputDir)
    {
        const int pilotRuns = 20;
        const double epsilon = 1.0; // потрібна точність оцінки часу очікування, год
        RunResult[] pilot = Experiment.Replicate(new ModelParameters(), Standard, pilotRuns, baseSeed: 500);
        double[] wait = pilot.Select(r => r.WaitingTime.Mean).ToArray();
        double sigma = Stats.StdDev(wait);
        double runs = sigma * sigma / (epsilon * epsilon * (1 - Beta));

        using var writer = new StreamWriter(Path.Combine(outputDir, "run-count.txt"));
        var output = new TeeWriter(Console.Out, writer);
        output.WriteLine($"Пробних прогонів: {pilotRuns}");
        output.WriteLine("Середній час очікування у прогонах, год: " +
                         string.Join("; ", wait.Select(w => w.ToString("F2"))));
        output.WriteLine($"Середнє: {wait.Average():F3} год, СКВ: {sigma:F3} год");
        output.WriteLine($"Точність: {epsilon} год, довірча ймовірність: {Beta}");
        output.WriteLine($"Потрібна кількість прогонів: {runs:F2} -> {Math.Ceiling(runs)}");
    }

    /// <summary>Статистичні характеристики вихідних величин за початкових значень змінних.</summary>
    public static void Characteristics(string outputDir)
    {
        RunResult[] r = Experiment.Replicate(new ModelParameters(), Standard, StandardRuns, baseSeed: 1000);
        using var writer = new StreamWriter(Path.Combine(outputDir, "characteristics.txt"));
        using var csv = new StreamWriter(Path.Combine(outputDir, "characteristics.csv"));
        var output = new TeeWriter(Console.Out, writer);
        output.WriteLine($"Прогонів: {StandardRuns}; перехідний період {Standard.WarmUpHours} год; " +
                         $"спостереження {Standard.ObservationHours} год");
        output.WriteLine($"{"Характеристика",-52}{"середнє",10}{"СКВ",10}{"мін",10}{"макс",10}{"±",8}");
        csv.WriteLine("name,mean,std,min,max,halfwidth");

        void Row(string name, Func<RunResult, double> mean, Func<RunResult, double>? std = null,
            Func<RunResult, double>? min = null, Func<RunResult, double>? max = null)
        {
            double[] means = r.Select(mean).ToArray();
            // СКВ усередині прогону усереднюється через дисперсії; без нього – розкид між прогонами
            double sd = std is null ? Stats.StdDev(means) : Math.Sqrt(r.Average(x => std(x) * std(x)));
            double lo = min is null ? means.Min() : r.Min(min);
            double hi = max is null ? means.Max() : r.Max(max);
            // похибка оцінки середнього за нерівністю Чебишева
            double half = Stats.StdDev(means) / Math.Sqrt(means.Length * (1 - Beta));
            output.WriteLine($"{name,-52}{means.Average(),10:F3}{sd,10:F3}{lo,10:F2}{hi,10:F2}{half,8:F3}");
            csv.WriteLine($"{name},{means.Average():F4},{sd:F4},{lo:F4},{hi:F4},{half:F4}");
        }

        Row("Використання розвантажувального доку", x => x.BerthUtilization);
        Row("Частка часу перекачування нафти", x => x.PumpingShare);
        Row("Використання навантажувального доку", x => x.LoadingBusyShare);
        Row("Танкерів під навантаженням", x => x.LoadingTankers.Mean, x => x.LoadingTankers.StdDev,
            x => x.LoadingTankers.Min, x => x.LoadingTankers.Max);
        Row("Частка часу постачання очисної установки", x => x.RefinerySupplyShare);
        Row("Об'єм нафти в сховищі тб", x => x.StorageVolume.Mean, x => x.StorageVolume.StdDev,
            x => x.StorageVolume.Min, x => x.StorageVolume.Max);
        Row("Час повного рейсу танкера год", x => x.RoundTripTime.Mean, x => x.RoundTripTime.StdDev,
            x => x.RoundTripTime.Min, x => x.RoundTripTime.Max);
        Row("Час очікування розвантаження год", x => x.WaitingTime.Mean, x => x.WaitingTime.StdDev,
            x => x.WaitingTime.Min, x => x.WaitingTime.Max);
        Row("Час перебування біля причалу год", x => x.BerthTime.Mean, x => x.BerthTime.StdDev,
            x => x.BerthTime.Min, x => x.BerthTime.Max);
        Row("Кількість танкерів у черзі", x => x.QueueLength.Mean, x => x.QueueLength.StdDev,
            x => x.QueueLength.Min, x => x.QueueLength.Max);
        Row("Передано на очищення тб/добу", x => x.ThroughputTbPerDay);

        int outages = r.Sum(x => x.SupplyOutages.Count);
        output.WriteLine($"Простоїв очисної установки в усіх прогонах: {outages}; " +
                         $"середня тривалість {(outages > 0 ? r.Where(x => x.SupplyOutages.Count > 0).Average(x => x.SupplyOutages.Mean) : 0):F2} год");
    }

    /// <summary>Залежність характеристик системи від кількості танкерів у флоті.</summary>
    public static void FleetSweep(string outputDir)
    {
        using var csv = new StreamWriter(Path.Combine(outputDir, "fleet-sweep.csv"));
        csv.WriteLine("fleet,supplyShare,supplySd,wait,waitSd,queue,trip,throughput,perTanker,berthUtil,storage");
        Console.WriteLine($"{"N",3}{"постач.",10}{"очік., год",12}{"черга",8}{"рейс, год",11}{"тб/добу",9}" +
                          $"{"на танкер",11}{"док",8}{"сховище",9}");
        for (int fleet = 8; fleet <= 20; fleet++)
        {
            var p = new ModelParameters { FleetSize = fleet };
            RunResult[] r = Experiment.Replicate(p, Standard, StandardRuns, baseSeed: 2000);
            double supply = r.Average(x => x.RefinerySupplyShare);
            double wait = r.Average(x => x.WaitingTime.Mean);
            double throughput = r.Average(x => x.ThroughputTbPerDay);
            Console.WriteLine($"{fleet,3}{supply,10:F4}{wait,12:F2}{r.Average(x => x.QueueLength.Mean),8:F3}" +
                              $"{r.Average(x => x.RoundTripTime.Mean),11:F2}{throughput,9:F2}{throughput / fleet,11:F3}" +
                              $"{r.Average(x => x.BerthUtilization),8:F4}{r.Average(x => x.StorageVolume.Mean),9:F2}");
            csv.WriteLine($"{fleet},{supply:F5},{Stats.StdDev(r.Select(x => x.RefinerySupplyShare).ToArray()):F5}," +
                          $"{wait:F3},{Stats.StdDev(r.Select(x => x.WaitingTime.Mean).ToArray()):F3}," +
                          $"{r.Average(x => x.QueueLength.Mean):F4},{r.Average(x => x.RoundTripTime.Mean):F3}," +
                          $"{throughput:F3},{throughput / fleet:F4},{r.Average(x => x.BerthUtilization):F4}," +
                          $"{r.Average(x => x.StorageVolume.Mean):F3}");
        }
    }
}
