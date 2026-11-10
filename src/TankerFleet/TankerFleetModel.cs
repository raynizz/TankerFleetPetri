using PetriSim;

namespace TankerFleet;

/// <summary>
/// Стохастична мережа Петрі системи перевезення нафти флотом танкерів
/// (Валдіз – Сіетл – сховище – очисна установка) разом зі збором статистики.
/// </summary>
public sealed class TankerFleetModel
{
    private const string CycleStart = "cycleStart";
    private const string QueueArrival = "queueArrival";
    private const string BerthStart = "berthStart";

    private readonly ModelParameters _p;
    private double _supplyResumedAt;
    private double _supplyStoppedAt = double.NaN;
    private double _nextSampleAt = double.PositiveInfinity;
    private double _sampleStep;

    public TankerFleetModel(ModelParameters parameters, int seed)
    {
        _p = parameters;
        Net = new PetriNet();
        BuildFleet();
        BuildStorage();
        BuildRefinery();
        BuildDockSchedule();
        AttachTimeProbes();

        Simulator = new Simulator(Net, seed);
        StorageVolume = Simulator.AddGauge("Об'єм нафти в сховищі, тб", () => Storage.Tokens * _p.PortionTb);
        BerthOccupied = Simulator.AddGauge("Розвантажувальний док зайнятий", () => 1 - BerthFree.Tokens);
        LoadingBusy = Simulator.AddGauge("Навантажувальний док зайнятий", () => Loading.ActiveChannels > 0 ? 1 : 0);
        Simulator.Advancing = OnAdvancing;
    }

    public PetriNet Net { get; }
    public Simulator Simulator { get; }

    // ---- позиції ----
    public Place NotArrived { get; private set; } = null!;
    public Place ArrivalPermit { get; private set; } = null!;
    public Place AtValdez { get; private set; } = null!;
    public Place Loaded { get; private set; } = null!;
    public Place UnloadQueue { get; private set; } = null!;
    public Place BerthFree { get; private set; } = null!;
    public Place AtBerth { get; private set; } = null!;
    public Place OilOnBoard { get; private set; } = null!;
    public Place PumpFree { get; private set; } = null!;
    public Place PortionPumped { get; private set; } = null!;
    public Place UnloadedFromTanker { get; private set; } = null!;
    public Place EmptyTankers { get; private set; } = null!;
    public Place Storage { get; private set; } = null!;
    public Place FreeVolume { get; private set; } = null!;
    public Place IntakeAllowed { get; private set; } = null!;
    public Place IntakeBlocked { get; private set; } = null!;
    public Place SupplyAllowed { get; private set; } = null!;
    public Place SupplyStopped { get; private set; } = null!;
    public Place PipelineFree { get; private set; } = null!;
    public Place PortionInPipeline { get; private set; } = null!;
    public Place Refined { get; private set; } = null!;
    public Place DockClosed { get; private set; } = null!;
    public Place DockOpen { get; private set; } = null!;
    public Place ShiftRunning { get; private set; } = null!;
    public Place ShiftOver { get; private set; } = null!;

    // ---- переходи ----
    public Transition Arrival { get; private set; } = null!;
    public Transition Loading { get; private set; } = null!;
    public Transition TripToSeattle { get; private set; } = null!;
    public Transition Berthing { get; private set; } = null!;
    public Transition Pumping { get; private set; } = null!;
    public Transition Crediting { get; private set; } = null!;
    public Transition Departure { get; private set; } = null!;
    public Transition TripToValdez { get; private set; } = null!;
    public Transition BlockIntake { get; private set; } = null!;
    public Transition ResumeIntake { get; private set; } = null!;
    public Transition Withdrawal { get; private set; } = null!;
    public Transition Refining { get; private set; } = null!;
    public Transition StopSupply { get; private set; } = null!;
    public Transition ResumeSupply { get; private set; } = null!;
    public Transition? NightBreak { get; private set; }
    public Transition? WorkingShift { get; private set; }
    public Transition? DockClosing { get; private set; }

    // ---- статистика ----
    public Gauge StorageVolume { get; }
    public Gauge BerthOccupied { get; }
    public Gauge LoadingBusy { get; }

    /// <summary>Тривалості повних рейсів танкерів, год.</summary>
    public SampleStat RoundTripTime { get; } = new();

    /// <summary>Час очікування танкерів у черзі на розвантаження, год.</summary>
    public SampleStat WaitingTime { get; } = new();

    /// <summary>Час перебування танкерів біля розвантажувального причалу, год.</summary>
    public SampleStat BerthTime { get; } = new();

    /// <summary>Тривалості періодів безперервного постачання очисної установки, год.</summary>
    public SampleStat SupplyPeriods { get; } = new();

    /// <summary>Тривалості простоїв очисної установки, год.</summary>
    public SampleStat SupplyOutages { get; } = new();

    /// <summary>Значення об'єму нафти в сховищі, зафіксовані з постійним кроком, тб.</summary>
    public SampleStat StorageSamples { get; } = new();

    /// <summary>Значення довжини черги на розвантаження, зафіксовані з постійним кроком.</summary>
    public SampleStat QueueSamples { get; } = new();

    /// <summary>Вмикає фіксацію стану сховища й черги з кроком <paramref name="stepHours"/>.</summary>
    public void EnableSampling(double stepHours)
    {
        _sampleStep = stepHours;
        _nextSampleAt = Simulator.Time + stepHours;
    }

    /// <summary>Імітація до моменту <paramref name="until"/>, год.</summary>
    public void Run(double until) => Simulator.Run(until);

    /// <summary>Відкидає статистику, накопичену до поточного моменту.</summary>
    public void ResetStatistics()
    {
        Simulator.ResetStatistics();
        RoundTripTime.Reset();
        WaitingTime.Reset();
        BerthTime.Reset();
        SupplyPeriods.Reset();
        SupplyOutages.Reset();
        StorageSamples.Reset();
        QueueSamples.Reset();
        if (double.IsNaN(_supplyStoppedAt)) _supplyResumedAt = Simulator.Time;
    }

    /// <summary>Кількість танкерів у всіх позиціях і переходах мережі (інваріант моделі).</summary>
    public int TankersInNet =>
        NotArrived.Tokens + Arrival.ActiveChannels + AtValdez.Tokens + Loading.ActiveChannels
        + Loaded.Tokens + TripToSeattle.ActiveChannels + UnloadQueue.Tokens + Berthing.ActiveChannels
        + AtBerth.Tokens + Departure.ActiveChannels + EmptyTankers.Tokens + TripToValdez.ActiveChannels;

    private void BuildFleet()
    {
        const double day = ModelParameters.HoursPerDay;

        // Перший танкер прибуває в нульовий момент, решта – з постійним інтервалом.
        NotArrived = Net.AddPlace("Танкери, що ще не прибули", _p.FleetSize - 1);
        ArrivalPermit = Net.AddPlace("Дозвіл на прибуття", 1);
        AtValdez = Net.AddPlace("Танкери у Валдізі", 1, tracked: true);
        Loaded = Net.AddPlace("Завантажені танкери", tracked: true);
        UnloadQueue = Net.AddPlace("Черга на розвантаження", tracked: true);
        BerthFree = Net.AddPlace("Причал вільний", 1);
        AtBerth = Net.AddPlace("Танкер біля причалу", tracked: true);
        OilOnBoard = Net.AddPlace("Нафта в танкері");
        PumpFree = Net.AddPlace("Насос вільний", 1);
        PortionPumped = Net.AddPlace("Порцію перекачано");
        UnloadedFromTanker = Net.AddPlace("Вивантажено з танкера");
        EmptyTankers = Net.AddPlace("Порожні танкери", tracked: true);

        Arrival = Net.AddTransition("Початкове прибуття", _p.InitialArrivalIntervalDays * day)
            .Input(NotArrived).Input(ArrivalPermit)
            .Output(AtValdez).Output(ArrivalPermit);

        Loading = Net.AddTransition("Навантаження",
                new UniformDelay(_p.LoadingMinDays * day, _p.LoadingMaxDays * day))
            .Input(AtValdez).Output(Loaded);

        TripToSeattle = Net.AddTransition("Рейс до Сіетла",
                new NormalDelay(_p.LoadedTripMeanDays * day, _p.LoadedTripSigmaDays * day))
            .Input(Loaded).Output(UnloadQueue);

        Berthing = Net.AddTransition("Постановка до причалу")
            .Input(UnloadQueue).Input(BerthFree)
            .Output(AtBerth).Output(OilOnBoard, _p.PayloadPortions);

        Departure = Net.AddTransition("Відхід від причалу")
            .Input(AtBerth).Input(UnloadedFromTanker, _p.PayloadPortions)
            .Output(BerthFree).Output(EmptyTankers);

        TripToValdez = Net.AddTransition("Рейс до Валдіза",
                new NormalDelay(_p.EmptyTripMeanDays * day, _p.EmptyTripSigmaDays * day))
            .Input(EmptyTankers).Output(AtValdez);
    }

    private void BuildStorage()
    {
        Storage = Net.AddPlace("Сховище", _p.InitialStoragePortions);
        FreeVolume = Net.AddPlace("Вільний об'єм сховища",
            _p.StorageCapacityPortions - _p.InitialStoragePortions);
        IntakeAllowed = Net.AddPlace("Приймання дозволено", 1);
        IntakeBlocked = Net.AddPlace("Приймання зупинено");
        DockOpen = Net.AddPlace("Док відчинено", _p.DockWorksAroundTheClock ? 1 : 0);

        // Порція перекачується лише у відчиненому доці й за дозволеного приймання.
        Pumping = Net.AddTransition("Перекачування порції", _p.UnloadPortionHours)
            .Input(OilOnBoard).Input(PumpFree).Info(DockOpen).Info(IntakeAllowed)
            .Output(PortionPumped);

        Crediting = Net.AddTransition("Зарахування порції", priority: 1)
            .Input(PortionPumped).Input(FreeVolume)
            .Output(Storage).Output(PumpFree).Output(UnloadedFromTanker);

        // Сховище заповнене вщерть – приймання зупиняється до зниження рівня до 80 %.
        BlockIntake = Net.AddTransition("Зупинка приймання", priority: 2)
            .Input(IntakeAllowed).Info(Storage, _p.StorageCapacityPortions)
            .Output(IntakeBlocked);

        ResumeIntake = Net.AddTransition("Відновлення приймання", priority: 2)
            .Input(IntakeBlocked).Info(FreeVolume, _p.ResumeIntakeFreePortions)
            .Output(IntakeAllowed);
    }

    private void BuildRefinery()
    {
        SupplyAllowed = Net.AddPlace("Постачання дозволено", 1);
        SupplyStopped = Net.AddPlace("Постачання зупинено");
        PipelineFree = Net.AddPlace("Трубопровід вільний", 1);
        PortionInPipeline = Net.AddPlace("Порція в трубопроводі");
        Refined = Net.AddPlace("Передано на очищення");

        Withdrawal = Net.AddTransition("Відбір порції")
            .Input(Storage).Input(PipelineFree).Info(SupplyAllowed)
            .Output(FreeVolume).Output(PortionInPipeline);

        Refining = Net.AddTransition("Постачання установки", _p.RefinePortionHours)
            .Input(PortionInPipeline)
            .Output(PipelineFree).Output(Refined);

        // Рівень упав до нижньої межі – постачання зупиняється, доки не накопичиться запас.
        StopSupply = Net.AddTransition("Зупинка постачання", priority: 2)
            .Input(SupplyAllowed).Info(PipelineFree)
            .Info(FreeVolume, _p.StorageCapacityPortions - _p.StopSupplyPortions)
            .Output(SupplyStopped);

        ResumeSupply = Net.AddTransition("Відновлення постачання", priority: 2)
            .Input(SupplyStopped).Info(Storage, _p.ResumeSupplyPortions)
            .Output(SupplyAllowed);

        StopSupply.Exited = (now, _) =>
        {
            SupplyPeriods.Add(now - _supplyResumedAt);
            _supplyStoppedAt = now;
        };
        ResumeSupply.Exited = (now, _) =>
        {
            SupplyOutages.Add(now - _supplyStoppedAt);
            _supplyStoppedAt = double.NaN;
            _supplyResumedAt = now;
        };
    }

    private void BuildDockSchedule()
    {
        if (_p.DockWorksAroundTheClock) return;

        DockClosed = Net.AddPlace("Док зачинено", 1);
        ShiftRunning = Net.AddPlace("Триває зміна");
        ShiftOver = Net.AddPlace("Зміну завершено");

        // Модельний час 0 відповідає 00:00, тому імітація починається з нічної перерви.
        NightBreak = Net.AddTransition("Нічна перерва", ModelParameters.HoursPerDay - _p.DockWorkingHours)
            .Input(DockClosed).Output(DockOpen).Output(ShiftRunning);

        WorkingShift = Net.AddTransition("Робоча зміна", _p.DockWorkingHours)
            .Input(ShiftRunning).Output(ShiftOver);

        // Найвищий пріоритет: о 24:00 док зачиняється раніше, ніж розпочнеться нова порція.
        DockClosing = Net.AddTransition("Закриття доку", priority: 3)
            .Input(ShiftOver).Input(DockOpen).Output(DockClosed);
    }

    /// <summary>Вимірювання часових характеристик танкерів за мітками маркерів.</summary>
    private void AttachTimeProbes()
    {
        Loading.Entered = (now, marker) =>
        {
            if (marker!.Stamps.TryGetValue(CycleStart, out double start))
                RoundTripTime.Add(now - start);
            marker.Stamps[CycleStart] = now;
        };
        TripToSeattle.Exited = (now, marker) => marker!.Stamps[QueueArrival] = now;
        Berthing.Entered = (now, marker) =>
        {
            WaitingTime.Add(now - marker!.Stamps[QueueArrival]);
            marker.Stamps[BerthStart] = now;
        };
        Departure.Entered = (now, marker) => BerthTime.Add(now - marker!.Stamps[BerthStart]);
    }

    private void OnAdvancing(double from, double to)
    {
        while (_nextSampleAt <= to)
        {
            StorageSamples.Add(Storage.Tokens * _p.PortionTb);
            QueueSamples.Add(UnloadQueue.Tokens);
            _nextSampleAt += _sampleStep;
        }
    }
}
