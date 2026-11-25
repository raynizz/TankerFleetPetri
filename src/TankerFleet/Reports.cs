using PetriSim;

namespace TankerFleet;

/// <summary>Команди консольного застосунку: прогони моделі та виведення результатів.</summary>
public static partial class Reports
{
    private const double Day = ModelParameters.HoursPerDay;

    /// <summary>Один прогін моделі з початковими значеннями вхідних змінних.</summary>
    public static void BaseRun(string outputDir)
    {
        var parameters = new ModelParameters();
        var settings = new RunSettings(WarmUpHours: 0, ObservationHours: 365 * Day);
        RunResult result = Experiment.Run(parameters, settings, seed: 1, out TankerFleetModel model);

        using var writer = new StreamWriter(Path.Combine(outputDir, "base-run.txt"));
        var output = new TeeWriter(Console.Out, writer);

        output.WriteLine($"Час моделювання: {settings.ObservationHours:F0} год, подій: {model.Simulator.Steps}");
        output.WriteLine();
        output.WriteLine("Позиції (маркери): середнє | СКВ | мін | макс | кінцеве");
        foreach (Place place in model.Net.Places)
            output.WriteLine($"  {place.Name,-28} {place.Stat.Mean,10:F4} {place.Stat.StdDev,10:F4} " +
                             $"{place.Stat.Min,6:F0} {place.Stat.Max,6:F0} {place.Tokens,8}");
        output.WriteLine();
        output.WriteLine("Переходи (активні канали): середнє | СКВ | мін | макс | входів");
        foreach (Transition transition in model.Net.Transitions)
            output.WriteLine($"  {transition.Name,-28} {transition.Stat.Mean,10:F4} {transition.Stat.StdDev,10:F4} " +
                             $"{transition.Stat.Min,6:F0} {transition.Stat.Max,6:F0} {transition.Entries,8}");
        output.WriteLine();
        PrintResult(output, result);
    }

    /// <summary>Протокол подій перших двох діб і однієї доби усталеного режиму.</summary>
    public static void Protocol(string outputDir)
    {
        // Протокол пишеться під час імітації, тому спроба, припинена через від'ємну затримку,
        // перезаписує файл з початку.
        Experiment.WithRestarts(1, seed => WriteProtocol(outputDir, seed));
        Console.WriteLine($"Протокол записано: {Path.Combine(outputDir, "protocol.txt")}");
    }

    private static bool WriteProtocol(string outputDir, int seed)
    {
        var model = new TankerFleetModel(new ModelParameters(), seed);
        using var writer = new StreamWriter(Path.Combine(outputDir, "protocol.txt"));
        writer.WriteLine("Порядок позицій у рядку маркірування:");
        for (int i = 0; i < model.Net.Places.Count; i++)
            writer.WriteLine($"  {i + 1,2}. {model.Net.Places[i].Name}");
        writer.WriteLine();

        model.Simulator.Protocol = writer;
        model.Run(2 * Day);
        model.Simulator.Protocol = null;
        model.Run(60 * Day);
        writer.WriteLine();
        writer.WriteLine("... (пропущено) ...");
        writer.WriteLine();
        model.Simulator.Protocol = writer;
        model.Run(61 * Day);
        return true;
    }

    public static void PrintResult(TextWriter output, RunResult r)
    {
        output.WriteLine("Вихідні характеристики моделі");
        output.WriteLine($"  Використання розвантажувального доку (зайнятий танкером): {r.BerthUtilization:F4}");
        output.WriteLine($"  Частка часу перекачування нафти:                          {r.PumpingShare:F4}");
        output.WriteLine($"  Використання навантажувального доку (частка часу):        {r.LoadingBusyShare:F4}");
        output.WriteLine($"  Танкерів під навантаженням:        {Describe(r.LoadingTankers)}");
        output.WriteLine($"  Частка часу постачання установки:                         {r.RefinerySupplyShare:F4}");
        output.WriteLine($"  Періоди постачання, год:           {Describe(r.SupplyPeriods)}");
        output.WriteLine($"  Простої установки, год:            {Describe(r.SupplyOutages)}");
        output.WriteLine($"  Об'єм нафти в сховищі, тб:         {Describe(r.StorageVolume)}");
        output.WriteLine($"  Час повного рейсу, год:            {Describe(r.RoundTripTime)}");
        output.WriteLine($"  Час очікування розвантаження, год: {Describe(r.WaitingTime)}");
        output.WriteLine($"  Час біля причалу, год:             {Describe(r.BerthTime)}");
        output.WriteLine($"  Танкерів у черзі:                  {Describe(r.QueueLength)}");
        output.WriteLine($"  Передано на очищення, тб/добу:                            {r.ThroughputTbPerDay:F2}");
        output.WriteLine($"  Розвантажено танкерів:                                    {r.TankersUnloaded}");
    }

    private static string Describe(Summary s) =>
        $"середнє {s.Mean,9:F3}  СКВ {s.StdDev,8:F3}  мін {s.Min,8:F2}  макс {s.Max,8:F2}" +
        (s.Count > 0 ? $"  n = {s.Count}" : "");
}

/// <summary>Дублює виведення в консоль і у файл.</summary>
public sealed class TeeWriter(params TextWriter[] writers) : TextWriter
{
    public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;

    public override void Write(char value)
    {
        foreach (TextWriter writer in writers) writer.Write(value);
    }
}
