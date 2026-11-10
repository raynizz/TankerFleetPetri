namespace PetriSim;

/// <summary>Часова затримка переходу: детермінована або випадкова величина.</summary>
public interface IDelay
{
    /// <summary>Генерує чергове значення затримки (невід'ємне).</summary>
    double Next(Random rng);

    /// <summary>Запис у позначеннях посібника: d, unif(d, s), norm(d, s), exp(d).</summary>
    string Notation { get; }
}

/// <summary>Детермінована затримка d.</summary>
public sealed record FixedDelay(double Value) : IDelay
{
    public double Next(Random rng) => Value;
    public string Notation => Format.Number(Value);
}

/// <summary>Рівномірний розподіл на інтервалі [Min; Max].</summary>
public sealed record UniformDelay(double Min, double Max) : IDelay
{
    public double Next(Random rng) => Min + (Max - Min) * rng.NextDouble();
    public string Notation => $"unif({Format.Number((Min + Max) / 2)}, {Format.Number((Max - Min) / 2)})";
}

/// <summary>
/// Нормальний розподіл із середнім Mean та відхиленням Sigma, зрізаний нулем:
/// від'ємні значення відкидаються й генеруються повторно, бо затримка не може бути від'ємною.
/// </summary>
public sealed record NormalDelay(double Mean, double Sigma) : IDelay
{
    public double Next(Random rng)
    {
        while (true)
        {
            // перетворення Бокса – Мюллера
            double u1 = 1.0 - rng.NextDouble();
            double u2 = rng.NextDouble();
            double z = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
            double value = Mean + Sigma * z;
            if (value >= 0) return value;
        }
    }

    public string Notation => $"norm({Format.Number(Mean)}, {Format.Number(Sigma)})";
}

/// <summary>Експоненціальний розподіл із середнім Mean.</summary>
public sealed record ExponentialDelay(double Mean) : IDelay
{
    public double Next(Random rng) => -Mean * Math.Log(1.0 - rng.NextDouble());
    public string Notation => $"exp({Format.Number(Mean)})";
}

internal static class Format
{
    public static string Number(double value) =>
        value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
}
