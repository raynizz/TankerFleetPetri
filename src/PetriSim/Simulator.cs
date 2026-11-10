namespace PetriSim;

/// <summary>Величина, обчислювана за станом мережі, для якої збирається статистика в часі.</summary>
public sealed class Gauge(string name, Func<double> value)
{
    public string Name { get; } = name;
    public Func<double> Value { get; } = value;
    public TimeWeightedStat Stat { get; } = new();
}

/// <summary>
/// Алгоритм імітації стохастичної мережі Петрі з часовими затримками, багатоканальними
/// та конфліктними переходами. Час просувається до найближчої події; у кожний момент
/// спершу виконується вихід маркерів з переходів, потім вхід маркерів у переходи.
/// </summary>
public sealed class Simulator
{
    /// <summary>Запобіжник від зациклення миттєвих переходів в одному моменті часу.</summary>
    private const int MaxFiringsPerInstant = 1_000_000;

    private readonly PetriNet _net;
    private readonly Random _rng;
    private readonly List<Gauge> _gauges = [];
    private readonly List<Transition> _buffer = [];
    private bool _started;

    public Simulator(PetriNet net, int seed)
    {
        _net = net;
        _rng = new Random(seed);
    }

    /// <summary>Поточний модельний час t.</summary>
    public double Time { get; private set; }

    /// <summary>Кількість оброблених моментів подій.</summary>
    public long Steps { get; private set; }

    public IReadOnlyList<Gauge> Gauges => _gauges;

    /// <summary>Викликається перед просуванням часу з t до tNext: (t, tNext).</summary>
    public Action<double, double>? Advancing { get; set; }

    /// <summary>Протокол подій; null – протокол не ведеться.</summary>
    public TextWriter? Protocol { get; set; }

    public Gauge AddGauge(string name, Func<double> value)
    {
        var gauge = new Gauge(name, value);
        _gauges.Add(gauge);
        return gauge;
    }

    /// <summary>Продовжує імітацію до моменту часу <paramref name="until"/>.</summary>
    public void Run(double until)
    {
        if (!_started)
        {
            _started = true;
            LogMarking("Початкове маркірування");
            EnterTransitions();
        }

        while (true)
        {
            double next = NextEventTime();
            bool finished = next > until;
            if (finished) next = until;

            CollectStatistics(next - Time);
            Advancing?.Invoke(Time, next);
            Time = next;
            if (finished) break;

            Steps++;
            ExitTransitions();
            EnterTransitions();
        }
    }

    /// <summary>Відкидає накопичену статистику (наприклад, після перехідного періоду).</summary>
    public void ResetStatistics()
    {
        foreach (Place place in _net.Places) place.Stat.Reset();
        foreach (Transition transition in _net.Transitions) transition.Stat.Reset();
        foreach (Gauge gauge in _gauges) gauge.Stat.Reset();
    }

    /// <summary>Найближча подія – найменший з моментів виходу маркерів з переходів.</summary>
    private double NextEventTime()
    {
        double min = double.PositiveInfinity;
        foreach (Transition transition in _net.Transitions)
            if (transition.NextExitTime < min)
                min = transition.NextExitTime;
        return min;
    }

    private void CollectStatistics(double duration)
    {
        if (duration <= 0) return;
        foreach (Place place in _net.Places) place.Stat.Add(place.Tokens, duration);
        foreach (Transition transition in _net.Transitions)
            transition.Stat.Add(transition.ActiveChannels, duration);
        foreach (Gauge gauge in _gauges) gauge.Stat.Add(gauge.Value(), duration);
    }

    /// <summary>Вихід маркерів з усіх каналів, момент виходу яких збігається з поточним часом.</summary>
    private void ExitTransitions()
    {
        _buffer.Clear();
        foreach (Transition transition in _net.Transitions)
            if (transition.NextExitTime == Time)
                _buffer.Add(transition);
        Shuffle(_buffer);

        foreach (Transition transition in _buffer)
        {
            while (transition.NextExitTime == Time)
            {
                transition.Exit(Time);
                Protocol?.WriteLine($"t = {Time:F4}: вихід з переходу «{transition.Name}»");
            }
        }

        LogMarking("  маркірування після виходу");
    }

    /// <summary>
    /// Вхід маркерів у переходи, доки існує перехід з виконаною умовою запуску. Конфлікт
    /// вирішується за пріоритетом, а серед рівнопріоритетних – випадково з вагами b.
    /// </summary>
    private void EnterTransitions()
    {
        for (int firings = 0; ; firings++)
        {
            if (firings > MaxFiringsPerInstant)
                throw new InvalidOperationException($"Зациклення запусків переходів у момент t = {Time}.");

            Transition? chosen = ChooseEnabled();
            if (chosen is null) break;

            double exitTime = chosen.Enter(Time, _rng);
            Protocol?.WriteLine(
                $"t = {Time:F4}: вхід у перехід «{chosen.Name}», вихід заплановано на {exitTime:F4}");
        }

        LogMarking("  маркірування після входу");
    }

    private Transition? ChooseEnabled()
    {
        _buffer.Clear();
        int topPriority = int.MinValue;
        foreach (Transition transition in _net.Transitions)
        {
            if (!transition.IsEnabled()) continue;
            if (transition.Priority > topPriority)
            {
                topPriority = transition.Priority;
                _buffer.Clear();
            }

            if (transition.Priority == topPriority) _buffer.Add(transition);
        }

        if (_buffer.Count == 0) return null;
        if (_buffer.Count == 1) return _buffer[0];

        double total = 0;
        foreach (Transition transition in _buffer) total += transition.Probability;
        double point = _rng.NextDouble() * total;
        foreach (Transition transition in _buffer)
        {
            point -= transition.Probability;
            if (point < 0) return transition;
        }

        return _buffer[^1];
    }

    private void Shuffle(List<Transition> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = _rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    private void LogMarking(string title)
    {
        if (Protocol is null) return;
        Protocol.WriteLine($"{title}: {string.Join(" ", _net.Places.Select(p => p.Tokens))}");
    }
}
