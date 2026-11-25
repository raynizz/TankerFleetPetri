namespace PetriSim;

/// <summary>
/// Мітка маркера. Правила запуску переходів її не враховують: мітка лише переноситься
/// разом із маркером і дає змогу виміряти час, проведений ним між двома подіями.
/// </summary>
public sealed class Marker
{
    public Dictionary<string, double> Stamps { get; } = [];
}

/// <summary>Позиція мережі Петрі.</summary>
public sealed class Place
{
    private readonly Queue<Marker>? _markers;

    internal Place(string name, int tokens, bool tracked)
    {
        Name = name;
        Tokens = tokens;
        if (tracked)
        {
            _markers = new Queue<Marker>();
            for (int i = 0; i < tokens; i++) _markers.Enqueue(new Marker());
        }
    }

    public string Name { get; }

    /// <summary>Поточне маркірування.</summary>
    public int Tokens { get; private set; }

    /// <summary>Чи зберігає позиція мітки маркерів (у порядку надходження, FIFO).</summary>
    public bool Tracked => _markers is not null;

    public TimeWeightedStat Stat { get; } = new();

    internal void Add(int count) => Tokens += count;

    internal void Remove(int count)
    {
        if (count > Tokens)
            throw new InvalidOperationException($"У позиції «{Name}» бракує маркерів.");
        Tokens -= count;
    }

    internal void Enqueue(Marker marker) => _markers!.Enqueue(marker);
    internal Marker Dequeue() => _markers!.Dequeue();
}

/// <summary>Вхідна дуга «позиція → перехід».</summary>
/// <param name="Multiplicity">Кратність дуги k.</param>
/// <param name="Informational">
/// Інформаційна дуга: наявність k маркерів перевіряється, але маркери не вилучаються.
/// </param>
public sealed record InputArc(Place Place, int Multiplicity, bool Informational);

/// <summary>Вихідна дуга «перехід → позиція» кратності k.</summary>
public sealed record OutputArc(Place Place, int Multiplicity);

/// <summary>
/// Перехід із часовою затримкою. Перехід багатоканальний: кожен вхід маркерів створює
/// окремий канал зі своїм моментом виходу. Кількість каналів обмежується лише
/// маркіруванням вхідних позицій.
/// </summary>
public sealed class Transition
{
    private readonly List<InputArc> _inputs = [];
    private readonly List<OutputArc> _outputs = [];
    private readonly PriorityQueue<Marker?, double> _channels = new();

    internal Transition(string name, IDelay delay, int priority, double probability)
    {
        if (probability <= 0 || probability > 1)
            throw new ArgumentOutOfRangeException(nameof(probability));
        Name = name;
        Delay = delay;
        Priority = priority;
        Probability = probability;
    }

    public string Name { get; }
    public IDelay Delay { get; }

    /// <summary>Пріоритет r: більше значення – вищий пріоритет.</summary>
    public int Priority { get; }

    /// <summary>Ймовірність запуску b серед конфліктних переходів однакового пріоритету.</summary>
    public double Probability { get; }

    public IReadOnlyList<InputArc> Inputs => _inputs;
    public IReadOnlyList<OutputArc> Outputs => _outputs;

    /// <summary>Кількість активних каналів |E_T|.</summary>
    public int ActiveChannels => _channels.Count;

    /// <summary>Загальна кількість входів маркерів у перехід.</summary>
    public long Entries { get; private set; }

    public TimeWeightedStat Stat { get; } = new();

    /// <summary>Спостерігач входу маркерів: (поточний час, мітка маркера).</summary>
    public Action<double, Marker?>? Entered { get; set; }

    /// <summary>Спостерігач виходу маркерів: (поточний час, мітка маркера).</summary>
    public Action<double, Marker?>? Exited { get; set; }

    public Transition Input(Place place, int multiplicity = 1)
    {
        _inputs.Add(new InputArc(place, multiplicity, Informational: false));
        return this;
    }

    public Transition Info(Place place, int multiplicity = 1)
    {
        _inputs.Add(new InputArc(place, multiplicity, Informational: true));
        return this;
    }

    public Transition Output(Place place, int multiplicity = 1)
    {
        _outputs.Add(new OutputArc(place, multiplicity));
        return this;
    }

    /// <summary>Найближчий момент виходу маркерів; нескінченність, якщо каналів немає.</summary>
    public double NextExitTime =>
        _channels.TryPeek(out _, out double time) ? time : double.PositiveInfinity;

    /// <summary>Предикат X(M, T): умова запуску переходу для поточного маркірування.</summary>
    public bool IsEnabled()
    {
        foreach (InputArc arc in _inputs)
            if (arc.Place.Tokens < arc.Multiplicity)
                return false;
        return true;
    }

    /// <summary>Вхід маркерів: вилучення з вхідних позицій і планування виходу.</summary>
    /// <returns>Запланований момент виходу з нового каналу.</returns>
    internal double Enter(double now, Random rng)
    {
        Marker? marker = null;
        foreach (InputArc arc in _inputs)
        {
            if (arc.Informational) continue;
            arc.Place.Remove(arc.Multiplicity);
            if (arc.Place.Tracked)
                for (int i = 0; i < arc.Multiplicity; i++)
                    marker = arc.Place.Dequeue();
        }

        // Від'ємна затримка означала б вихід маркерів у минулому, тому імітація припиняється.
        double delay = Delay.Next(rng);
        if (delay < 0) throw new NegativeDelayException(Name, delay, now);

        double exitTime = now + delay;
        _channels.Enqueue(marker, exitTime);
        Entries++;
        Entered?.Invoke(now, marker);
        return exitTime;
    }

    /// <summary>Вихід маркерів з одного каналу: додавання у вихідні позиції.</summary>
    internal void Exit(double now)
    {
        Marker? marker = _channels.Dequeue();
        foreach (OutputArc arc in _outputs)
        {
            arc.Place.Add(arc.Multiplicity);
            if (arc.Place.Tracked)
                for (int i = 0; i < arc.Multiplicity; i++)
                    arc.Place.Enqueue(i == 0 && marker is not null ? marker : new Marker());
        }

        Exited?.Invoke(now, marker);
    }
}

/// <summary>Стохастична мережа Петрі: множини позицій і переходів.</summary>
public sealed class PetriNet
{
    private readonly List<Place> _places = [];
    private readonly List<Transition> _transitions = [];

    public IReadOnlyList<Place> Places => _places;
    public IReadOnlyList<Transition> Transitions => _transitions;

    public Place AddPlace(string name, int tokens = 0, bool tracked = false)
    {
        var place = new Place(name, tokens, tracked);
        _places.Add(place);
        return place;
    }

    public Transition AddTransition(string name, IDelay delay, int priority = 0, double probability = 1.0)
    {
        var transition = new Transition(name, delay, priority, probability);
        _transitions.Add(transition);
        return transition;
    }

    public Transition AddTransition(string name, double delay = 0, int priority = 0, double probability = 1.0) =>
        AddTransition(name, new FixedDelay(delay), priority, probability);
}
