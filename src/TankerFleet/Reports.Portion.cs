namespace TankerFleet;

public static partial class Reports
{
    /// <summary>Чутливість результатів до об'єму порції нафти, якій відповідає один маркер.</summary>
    public static void PortionSensitivity(string outputDir)
    {
        double[] portions = [2.5, 1.25, 0.5, 0.25, 0.125];
        var settings = new RunSettings(WarmUpHours: 100 * Day, ObservationHours: 1000 * Day);
        using var csv = new StreamWriter(Path.Combine(outputDir, "portion.csv"));
        csv.WriteLine("portion,throughput,supplyShare,berthUtil,storageMean,storageStd,queueMean,waitMean,tripMean,berthTime");
        Console.WriteLine($"{"порція",8}{"тб/добу",9}{"постач.",9}{"док",8}{"сховище",9}{"СКВ",8}{"черга",8}" +
                          $"{"очік.",8}{"рейс",9}{"причал",8}");
        foreach (double portion in portions)
        {
            RunResult[] r = Experiment.Replicate(new ModelParameters { PortionTb = portion }, settings, 20);
            double[] row =
            [
                r.Average(x => x.ThroughputTbPerDay), r.Average(x => x.RefinerySupplyShare),
                r.Average(x => x.BerthUtilization), r.Average(x => x.StorageVolume.Mean),
                r.Average(x => x.StorageVolume.StdDev), r.Average(x => x.QueueLength.Mean),
                r.Average(x => x.WaitingTime.Mean), r.Average(x => x.RoundTripTime.Mean),
                r.Average(x => x.BerthTime.Mean),
            ];
            Console.WriteLine($"{portion,8}{row[0],9:F2}{row[1],9:F4}{row[2],8:F4}{row[3],9:F2}{row[4],8:F2}" +
                              $"{row[5],8:F3}{row[6],8:F2}{row[7],9:F2}{row[8],8:F2}");
            csv.WriteLine($"{portion},{string.Join(",", row.Select(x => x.ToString("F4")))}");
        }
    }
}
