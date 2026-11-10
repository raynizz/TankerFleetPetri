namespace PetriSim;

/// <summary>
/// Статистика величини, що змінюється в часі стрибками (маркірування позиції, кількість
/// активних каналів переходу). Спостереження зважуються тривалістю інтервалу, протягом
/// якого значення залишалося незмінним.
/// </summary>
public sealed class TimeWeightedStat
{
    private double _sum;
    private double _sumOfSquares;

    public double TotalTime { get; private set; }
    public double Min { get; private set; } = double.PositiveInfinity;
    public double Max { get; private set; } = double.NegativeInfinity;

    public void Add(double value, double duration)
    {
        if (duration <= 0) return;
        _sum += value * duration;
        _sumOfSquares += value * value * duration;
        TotalTime += duration;
        if (value < Min) Min = value;
        if (value > Max) Max = value;
    }

    public double Mean => TotalTime > 0 ? _sum / TotalTime : 0;

    public double StdDev
    {
        get
        {
            if (TotalTime <= 0) return 0;
            double variance = _sumOfSquares / TotalTime - Mean * Mean;
            return variance > 0 ? Math.Sqrt(variance) : 0;
        }
    }

    public void Reset()
    {
        _sum = _sumOfSquares = TotalTime = 0;
        Min = double.PositiveInfinity;
        Max = double.NegativeInfinity;
    }
}

/// <summary>Статистика вибірки окремих спостережень (наприклад, тривалостей рейсів).</summary>
public sealed class SampleStat
{
    private readonly List<double> _values = [];

    public IReadOnlyList<double> Values => _values;
    public int Count => _values.Count;

    public void Add(double value) => _values.Add(value);
    public void Reset() => _values.Clear();

    public double Mean => _values.Count > 0 ? _values.Average() : 0;
    public double Min => _values.Count > 0 ? _values.Min() : 0;
    public double Max => _values.Count > 0 ? _values.Max() : 0;

    /// <summary>Незміщена оцінка середнього квадратичного відхилення.</summary>
    public double StdDev
    {
        get
        {
            if (_values.Count < 2) return 0;
            double mean = Mean;
            double sum = 0;
            foreach (double v in _values) sum += (v - mean) * (v - mean);
            return Math.Sqrt(sum / (_values.Count - 1));
        }
    }
}
