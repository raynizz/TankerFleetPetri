namespace TankerFleet;

public static partial class Reports
{
    private const double Alpha = 0.05;

    /// <summary>
    /// Двофакторний дисперсійний аналіз з повторними спостереженнями:
    /// фактор A – кількість танкерів, фактор B – місткість сховища.
    /// </summary>
    public static void Anova(string outputDir)
    {
        int[] fleets = [14, 15, 16];
        double[] capacities = [200, 300, 400];
        int a = fleets.Length, b = capacities.Length, p = StandardRuns;

        var cells = new RunResult[a, b][];
        for (int i = 0; i < a; i++)
        for (int j = 0; j < b; j++)
        {
            var parameters = new ModelParameters { FleetSize = fleets[i], StorageCapacityTb = capacities[j] };
            cells[i, j] = Experiment.Replicate(parameters, Standard, p, baseSeed: 3000 + 100 * (i * b + j));
        }

        using var writer = new StreamWriter(Path.Combine(outputDir, "anova.txt"));
        var output = new TeeWriter(Console.Out, writer);
        output.WriteLine($"Рівні фактора A (танкерів): {string.Join(", ", fleets)}");
        output.WriteLine($"Рівні фактора B (місткість, тб): {string.Join(", ", capacities)}");
        output.WriteLine($"Повторних прогонів у кожній точці плану: {p}");

        Analyse(output, "Середній час очікування розвантаження, год", cells, r => r.WaitingTime.Mean);
        Analyse(output, "Частка часу постачання очисної установки, %", cells, r => 100 * r.RefinerySupplyShare);
    }

    private static void Analyse(TextWriter output, string title, RunResult[,][] cells,
        Func<RunResult, double> response)
    {
        int a = cells.GetLength(0), b = cells.GetLength(1), p = cells[0, 0].Length;
        var y = new double[a, b][];
        var cellMean = new double[a, b];
        var meanA = new double[a];
        var meanB = new double[b];
        double total = 0;
        for (int i = 0; i < a; i++)
        for (int j = 0; j < b; j++)
        {
            y[i, j] = cells[i, j].Select(response).ToArray();
            cellMean[i, j] = y[i, j].Average();
            meanA[i] += cellMean[i, j] / b;
            meanB[j] += cellMean[i, j] / a;
            total += cellMean[i, j] / (a * b);
        }

        double ssA = 0, ssB = 0, ssAb = 0, ssE = 0;
        for (int i = 0; i < a; i++) ssA += b * p * Math.Pow(meanA[i] - total, 2);
        for (int j = 0; j < b; j++) ssB += a * p * Math.Pow(meanB[j] - total, 2);
        for (int i = 0; i < a; i++)
        for (int j = 0; j < b; j++)
        {
            ssAb += p * Math.Pow(cellMean[i, j] - meanA[i] - meanB[j] + total, 2);
            foreach (double value in y[i, j]) ssE += Math.Pow(value - cellMean[i, j], 2);
        }

        int dfA = a - 1, dfB = b - 1, dfAb = dfA * dfB, dfE = a * b * (p - 1);
        double msE = ssE / dfE;

        output.WriteLine();
        output.WriteLine(title);
        output.WriteLine("Середні значення відгуку в точках плану (рядки – рівні A, стовпці – рівні B):");
        for (int i = 0; i < a; i++)
            output.WriteLine("  " + string.Join("  ", Enumerable.Range(0, b).Select(j => $"{cellMean[i, j],9:F3}"))
                                  + $"  | {meanA[i],9:F3}");
        output.WriteLine("  " + string.Join("  ", meanB.Select(m => $"{m,9:F3}")) + $"  | {total,9:F3}");
        output.WriteLine($"{"Джерело",-14}{"SS",14}{"df",6}{"MS",14}{"F",12}{"Fкр",8}  висновок");

        void Line(string name, double ss, int df)
        {
            double f = ss / df / msE;
            double critical = Stats.FisherCritical(Alpha, df, dfE);
            output.WriteLine($"{name,-14}{ss,14:F4}{df,6}{ss / df,14:F4}{f,12:F3}{critical,8:F3}  " +
                             (f > critical ? "вплив значущий" : "вплив незначущий"));
        }

        Line("Фактор A", ssA, dfA);
        Line("Фактор B", ssB, dfB);
        Line("Взаємодія AB", ssAb, dfAb);
        output.WriteLine($"{"Залишок",-14}{ssE,14:F4}{dfE,6}{msE,14:F4}");
        output.WriteLine($"{"Разом",-14}{ssA + ssB + ssAb + ssE,14:F4}{a * b * p - 1,6}");
    }

    /// <summary>Пробні прогони для пропозицій щодо поліпшення системи.</summary>
    public static void Proposals(string outputDir)
    {
        var b = new ModelParameters();
        Variant[] variants =
        [
            new("Початкова система", b),
            new("Сховище 300 тб", b with { StorageCapacityTb = 300 }),
            new("Сховище 400 тб", b with { StorageCapacityTb = 400 }),
            new("14 танкерів", b with { FleetSize = 14 }),
            new("14 танкерів + сховище 300 тб", b with { FleetSize = 14, StorageCapacityTb = 300 }),
            new("14 танкерів + сховище 400 тб", b with { FleetSize = 14, StorageCapacityTb = 400 }),
            new("14 танкерів + док цілодобово", b with { FleetSize = 14, DockWorkingHours = 24 }),
            new("14 танкерів + сховище 400 тб + док цілодобово",
                b with { FleetSize = 14, StorageCapacityTb = 400, DockWorkingHours = 24 }),
            new("13 танкерів + сховище 400 тб + док цілодобово",
                b with { FleetSize = 13, StorageCapacityTb = 400, DockWorkingHours = 24 }),
        ];

        using var csv = new StreamWriter(Path.Combine(outputDir, "proposals.csv"));
        csv.WriteLine("variant,supplyShare,outagesPerYear,wait,queue,trip,throughput,berthUtil,storage");
        Console.WriteLine($"{"Варіант",-48}{"постач., %",11}{"простоїв/рік",13}{"очік.",8}{"черга",8}" +
                          $"{"рейс",9}{"тб/добу",9}{"док",8}{"сховище",9}");
        foreach (Variant v in variants)
        {
            RunResult[] r = Experiment.Replicate(v.Parameters, Standard, StandardRuns, baseSeed: 5000);
            double outages = r.Average(x => x.SupplyOutages.Count) / (Standard.ObservationHours / Day / 365);
            double[] row =
            [
                100 * r.Average(x => x.RefinerySupplyShare), outages, r.Average(x => x.WaitingTime.Mean),
                r.Average(x => x.QueueLength.Mean), r.Average(x => x.RoundTripTime.Mean),
                r.Average(x => x.ThroughputTbPerDay), r.Average(x => x.BerthUtilization),
                r.Average(x => x.StorageVolume.Mean),
            ];
            Console.WriteLine($"{v.Name,-48}{row[0],11:F3}{row[1],13:F2}{row[2],8:F2}{row[3],8:F3}" +
                              $"{row[4],9:F2}{row[5],9:F2}{row[6],8:F4}{row[7],9:F2}");
            csv.WriteLine($"{v.Name},{string.Join(",", row.Select(x => x.ToString("F4")))}");
        }
    }
}
