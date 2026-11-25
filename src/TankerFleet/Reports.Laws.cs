namespace TankerFleet;

public static partial class Reports
{
    /// <summary>Гіпотеза про закон розподілу: назва, кількість оцінених параметрів, функція розподілу.</summary>
    private sealed record Hypothesis(string Name, string Parameters, int EstimatedParameters,
        Func<double, double> Cdf);

    private sealed record FitResult(Hypothesis Hypothesis, double ChiSquare, int DegreesOfFreedom,
        double Critical, double[] Expected)
    {
        public bool Accepted => DegreesOfFreedom > 0 && ChiSquare < Critical;
    }

    /// <summary>
    /// Ідентифікація законів розподілу вихідних величин. З кожного незалежного прогону
    /// береться одне спостереження, тому елементи вибірки незалежні.
    /// </summary>
    public static void Laws(string outputDir)
    {
        const int observations = 500;
        var trip = new double[observations];
        var wait = new double[observations];
        var storage = new double[observations];
        var queue = new double[observations];
        var parameters = new ModelParameters();

        Parallel.For(0, observations, i =>
        {
            TankerFleetModel model = Experiment.WithRestarts(7000 + i, seed =>
            {
                var m = new TankerFleetModel(parameters, seed);
                // момент спостереження зсувається в межах доби, щоб охопити добовий цикл роботи доку
                m.Run(Standard.WarmUpHours + i % 24);
                return m;
            });
            storage[i] = model.StorageVolume.Value();
            queue[i] = model.UnloadQueue.Tokens;
            trip[i] = model.RoundTripTime.Values[^1];
            wait[i] = model.WaitingTime.Values[^1];
        });

        using var writer = new StreamWriter(Path.Combine(outputDir, "laws.txt"));
        var output = new TeeWriter(Console.Out, writer);
        output.WriteLine($"Обсяг кожної вибірки: {observations} незалежних спостережень");

        Identify(output, outputDir, "trip", "Час повного рейсу танкера, год", trip, discrete: false);
        Identify(output, outputDir, "wait", "Час очікування розвантаження, год", wait, discrete: false);
        Identify(output, outputDir, "storage", "Об'єм нафти в сховищі, тб", storage, discrete: false);
        Identify(output, outputDir, "queue", "Кількість танкерів у черзі", queue, discrete: true);
    }

    private static void Identify(TextWriter output, string outputDir, string key, string title,
        double[] sample, bool discrete)
    {
        int n = sample.Length;
        double mean = sample.Average(), sd = Stats.StdDev(sample), min = sample.Min(), max = sample.Max();

        // межі інтервалів гістограми
        double[] edges;
        if (discrete)
        {
            edges = Enumerable.Range(0, (int)max + 2).Select(k => k - 0.5).ToArray();
        }
        else
        {
            int bins = (int)Math.Round(1 + 3.322 * Math.Log10(n)); // правило Стерджеса
            edges = Enumerable.Range(0, bins + 1).Select(k => min + (max - min) * k / bins).ToArray();
        }

        var observed = new double[edges.Length - 1];
        foreach (double value in sample)
        {
            int index = Array.FindLastIndex(edges, e => e <= value);
            observed[Math.Clamp(index, 0, observed.Length - 1)]++;
        }

        var hypotheses = new List<Hypothesis>();
        if (discrete)
        {
            hypotheses.Add(new("Пуассона", $"λ = {mean:F3}", 1, x => PoissonCdf(Math.Floor(x), mean)));
            // біноміальний закон: параметри за методом моментів (потрібно, щоб дисперсія була меншою за середнє)
            double variance = sd * sd;
            if (variance < mean)
            {
                int trials = Math.Max((int)Math.Round(mean * mean / (mean - variance)), (int)max);
                double success = mean / trials;
                hypotheses.Add(new("біноміальний", $"n = {trials}; p = {success:F3}", 2,
                    x => BinomialCdf(Math.Floor(x), trials, success)));
            }

            double q = 1 / (1 + mean);
            hypotheses.Add(new("геометричний", $"p = {q:F3}", 1,
                x => x < 0 ? 0 : 1 - Math.Pow(1 - q, Math.Floor(x) + 1)));
        }
        else
        {
            hypotheses.Add(new("нормальний", $"a = {mean:F2}; σ = {sd:F2}", 2,
                x => Stats.NormalCdf((x - mean) / sd)));
            hypotheses.Add(new("рівномірний", $"[{min:F2}; {max:F2}]", 2,
                x => Math.Clamp((x - min) / (max - min), 0, 1)));
            if (min >= 0)
                hypotheses.Add(new("експоненціальний", $"середнє = {mean:F2}", 1,
                    x => x <= 0 ? 0 : 1 - Math.Exp(-x / mean)));
        }

        output.WriteLine();
        output.WriteLine($"{title}: середнє {mean:F3}, СКВ {sd:F3}, мін {min:F2}, макс {max:F2}");
        FitResult? best = null;
        foreach (Hypothesis hypothesis in hypotheses)
        {
            FitResult fit = ChiSquareTest(hypothesis, edges, observed, n);
            output.WriteLine($"  {hypothesis.Name,-18} {hypothesis.Parameters,-28} χ² = {fit.ChiSquare,9:F2}  " +
                             $"df = {fit.DegreesOfFreedom,2}  χ²кр = {fit.Critical,7:F2}  " +
                             (fit.Accepted ? "не суперечить" : "відхилено"));
            if (best is null || fit.ChiSquare < best.ChiSquare) best = fit;
        }

        using var csv = new StreamWriter(Path.Combine(outputDir, $"hist-{key}.csv"));
        csv.WriteLine("center,observed,expected");
        for (int i = 0; i < observed.Length; i++)
            csv.WriteLine($"{(edges[i] + edges[i + 1]) / 2:F3},{observed[i] / n:F5},{best!.Expected[i] / n:F5}");
    }

    /// <summary>Критерій згоди χ² з об'єднанням інтервалів, де очікувана частота менша за 5.</summary>
    private static FitResult ChiSquareTest(Hypothesis hypothesis, double[] edges, double[] observed, int n)
    {
        int bins = observed.Length;
        var expected = new double[bins];
        for (int i = 0; i < bins; i++)
        {
            double low = i == 0 ? 0 : hypothesis.Cdf(edges[i]);
            double high = i == bins - 1 ? 1 : hypothesis.Cdf(edges[i + 1]);
            expected[i] = n * (high - low);
        }

        double chi = 0, o = 0, e = 0;
        int groups = 0;
        for (int i = 0; i < bins; i++)
        {
            o += observed[i];
            e += expected[i];
            // останню неповну групу приєднуємо до попередньої, додавши її внесок окремо
            if (e >= 5 || i == bins - 1)
            {
                if (e > 0) chi += (o - e) * (o - e) / e;
                groups++;
                o = e = 0;
            }
        }

        int df = groups - 1 - hypothesis.EstimatedParameters;
        double critical = df > 0 ? Stats.ChiSquareCritical(Alpha, df) : 0;
        return new FitResult(hypothesis, chi, df, critical, expected);
    }

    private static double BinomialCdf(double k, int trials, double success)
    {
        if (k < 0) return 0;
        double sum = 0;
        for (int i = 0; i <= Math.Min((int)k, trials); i++)
            sum += Math.Exp(Stats.LogGamma(trials + 1) - Stats.LogGamma(i + 1) - Stats.LogGamma(trials - i + 1)
                            + i * Math.Log(success) + (trials - i) * Math.Log(1 - success));
        return Math.Min(sum, 1);
    }

    private static double PoissonCdf(double k, double lambda)
    {
        if (k < 0) return 0;
        double term = Math.Exp(-lambda), sum = term;
        for (int i = 1; i <= (int)k; i++)
        {
            term *= lambda / i;
            sum += term;
        }

        return Math.Min(sum, 1);
    }
}
