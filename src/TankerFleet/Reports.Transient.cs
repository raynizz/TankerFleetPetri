namespace TankerFleet;

public static partial class Reports
{
    /// <summary>
    /// Дослідження перехідного періоду: динаміка середнього часу очікування, обчисленого
    /// на інтервалі [0; t], для кількох незалежних прогонів.
    /// </summary>
    public static void Transient(string outputDir)
    {
        const int runs = 6;
        const double horizon = 3000 * Day;
        const double step = 25 * Day;
        int points = (int)(horizon / step);
        var wait = new double[runs, points];
        var queue = new double[runs, points];

        Parallel.For(0, runs, run =>
        {
            Experiment.WithRestarts(100 + run, seed =>
            {
                var model = new TankerFleetModel(new ModelParameters(), seed);
                for (int k = 0; k < points; k++)
                {
                    model.Run((k + 1) * step);
                    wait[run, k] = model.WaitingTime.Mean;
                    queue[run, k] = model.UnloadQueue.Stat.Mean;
                }

                return true;
            });
        });

        using var csv = new StreamWriter(Path.Combine(outputDir, "transient.csv"));
        csv.WriteLine("t," + string.Join(",", Enumerable.Range(1, runs).Select(i => $"w{i}"))
                           + ",spread," + string.Join(",", Enumerable.Range(1, runs).Select(i => $"q{i}")));
        for (int k = 0; k < points; k++)
        {
            var w = Enumerable.Range(0, runs).Select(r => wait[r, k]).ToArray();
            var q = Enumerable.Range(0, runs).Select(r => queue[r, k]).ToArray();
            csv.WriteLine($"{(k + 1) * step:F0},{string.Join(",", w.Select(x => x.ToString("F3")))}," +
                          $"{w.Max() - w.Min():F3},{string.Join(",", q.Select(x => x.ToString("F4")))}");
            if ((k + 1) % 8 == 0)
                Console.WriteLine($"t = {(k + 1) * step,7:F0} год: " +
                                  $"{string.Join(" ", w.Select(x => x.ToString("F2")))}  розмах {w.Max() - w.Min():F2}");
        }
    }
}
