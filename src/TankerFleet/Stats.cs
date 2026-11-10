namespace TankerFleet;

/// <summary>Функції розподілів і квантилі, потрібні для критеріїв χ² та Фішера.</summary>
public static class Stats
{
    public static double Mean(IReadOnlyList<double> values) => values.Average();

    /// <summary>Незміщена оцінка дисперсії.</summary>
    public static double Variance(IReadOnlyList<double> values)
    {
        double mean = Mean(values);
        return values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1);
    }

    public static double StdDev(IReadOnlyList<double> values) => Math.Sqrt(Variance(values));

    /// <summary>Функція стандартного нормального розподілу Φ(x).</summary>
    public static double NormalCdf(double x) => 0.5 * Erfc(-x / Math.Sqrt(2.0));

    /// <summary>Функція розподілу χ² з <paramref name="df"/> ступенями вільності.</summary>
    public static double ChiSquareCdf(double x, int df) => x <= 0 ? 0 : GammaP(df / 2.0, x / 2.0);

    /// <summary>Функція розподілу Фішера F(d1, d2).</summary>
    public static double FisherCdf(double x, int d1, int d2) =>
        x <= 0 ? 0 : BetaI(d1 / 2.0, d2 / 2.0, d1 * x / (d1 * x + d2));

    /// <summary>Критичне значення χ² для рівня значущості <paramref name="alpha"/>.</summary>
    public static double ChiSquareCritical(double alpha, int df) =>
        Quantile(x => ChiSquareCdf(x, df), 1 - alpha);

    /// <summary>Критичне значення критерію Фішера для рівня значущості <paramref name="alpha"/>.</summary>
    public static double FisherCritical(double alpha, int d1, int d2) =>
        Quantile(x => FisherCdf(x, d1, d2), 1 - alpha);

    private static double Quantile(Func<double, double> cdf, double probability)
    {
        double low = 0, high = 1;
        while (cdf(high) < probability) high *= 2;
        for (int i = 0; i < 200; i++)
        {
            double middle = (low + high) / 2;
            if (cdf(middle) < probability) low = middle;
            else high = middle;
        }

        return (low + high) / 2;
    }

    public static double LogGamma(double x)
    {
        // апроксимація Ланцоша
        double[] c =
        [
            76.18009172947146, -86.50532032941677, 24.01409824083091,
            -1.231739572450155, 0.1208650973866179e-2, -0.5395239384953e-5
        ];
        double y = x;
        double tmp = x + 5.5;
        tmp -= (x + 0.5) * Math.Log(tmp);
        double series = 1.000000000190015;
        foreach (double coefficient in c) series += coefficient / ++y;
        return -tmp + Math.Log(2.5066282746310005 * series / x);
    }

    /// <summary>Регуляризована неповна гамма-функція P(a, x).</summary>
    private static double GammaP(double a, double x)
    {
        if (x < a + 1)
        {
            double term = 1 / a, sum = term;
            for (int n = 1; n < 1000; n++)
            {
                term *= x / (a + n);
                sum += term;
                if (Math.Abs(term) < Math.Abs(sum) * 1e-15) break;
            }

            return sum * Math.Exp(-x + a * Math.Log(x) - LogGamma(a));
        }

        // ланцюговий дріб для Q(a, x)
        const double tiny = 1e-300;
        double b = x + 1 - a, c = 1 / tiny, d = 1 / b, h = d;
        for (int i = 1; i < 1000; i++)
        {
            double an = -i * (i - a);
            b += 2;
            d = an * d + b;
            if (Math.Abs(d) < tiny) d = tiny;
            c = b + an / c;
            if (Math.Abs(c) < tiny) c = tiny;
            d = 1 / d;
            double delta = d * c;
            h *= delta;
            if (Math.Abs(delta - 1) < 1e-15) break;
        }

        return 1 - Math.Exp(-x + a * Math.Log(x) - LogGamma(a)) * h;
    }

    /// <summary>Регуляризована неповна бета-функція I_x(a, b).</summary>
    private static double BetaI(double a, double b, double x)
    {
        if (x <= 0) return 0;
        if (x >= 1) return 1;
        double front = Math.Exp(LogGamma(a + b) - LogGamma(a) - LogGamma(b)
                                + a * Math.Log(x) + b * Math.Log(1 - x));
        return x < (a + 1) / (a + b + 2)
            ? front * BetaFraction(a, b, x) / a
            : 1 - front * BetaFraction(b, a, 1 - x) / b;
    }

    private static double BetaFraction(double a, double b, double x)
    {
        const double tiny = 1e-300;
        double c = 1, d = 1 - (a + b) * x / (a + 1);
        if (Math.Abs(d) < tiny) d = tiny;
        d = 1 / d;
        double h = d;
        for (int m = 1; m < 1000; m++)
        {
            int m2 = 2 * m;
            double aa = m * (b - m) * x / ((a + m2 - 1) * (a + m2));
            d = 1 + aa * d;
            if (Math.Abs(d) < tiny) d = tiny;
            c = 1 + aa / c;
            if (Math.Abs(c) < tiny) c = tiny;
            d = 1 / d;
            h *= d * c;
            aa = -(a + m) * (a + b + m) * x / ((a + m2) * (a + m2 + 1));
            d = 1 + aa * d;
            if (Math.Abs(d) < tiny) d = tiny;
            c = 1 + aa / c;
            if (Math.Abs(c) < tiny) c = tiny;
            d = 1 / d;
            double delta = d * c;
            h *= delta;
            if (Math.Abs(delta - 1) < 1e-15) break;
        }

        return h;
    }

    private static double Erfc(double x)
    {
        double z = Math.Abs(x);
        double result = 1 - GammaP(0.5, z * z);
        return x >= 0 ? result : 2 - result;
    }
}
