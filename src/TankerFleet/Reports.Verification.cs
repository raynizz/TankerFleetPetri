using PetriSim;

namespace TankerFleet;

public static partial class Reports
{
    private sealed record Variant(string Name, ModelParameters Parameters);

    /// <summary>
    /// Верифікація: прогони за різних значень вхідних змінних, порівняння з оцінками,
    /// отриманими з балансу потоків, і перевірка інваріантів мережі Петрі.
    /// </summary>
    public static void Verification(string outputDir)
    {
        var b = new ModelParameters();
        Variant[] variants =
        [
            new("Початкові значення", b),
            new("Танкерів 5", b with { FleetSize = 5 }),
            new("Танкерів 10", b with { FleetSize = 10 }),
            new("Танкерів 20", b with { FleetSize = 20 }),
            new("Танкерів 30", b with { FleetSize = 30 }),
            new("Сховище 400 тб", b with { StorageCapacityTb = 400 }),
            new("Док цілодобово", b with { DockWorkingHours = 24 }),
            new("Док 12 год", b with { DockWorkingHours = 12 }),
            new("Очищення 300 тб/добу", b with { RefineRateTbPerDay = 300 }),
            new("Розвантаження 600 тб/добу", b with { UnloadRateTbPerDay = 600 }),
            new("Навантаження 1 доба", b with { LoadingMinDays = 0.9, LoadingMaxDays = 1.1 }),
            new("Рейс із вантажем 7 діб", b with { LoadedTripMeanDays = 7 }),
            new("Рейс без вантажу 6 діб", b with { EmptyTripMeanDays = 6 }),
            new("Без розкиду часу рейсів", b with { LoadedTripSigmaDays = 0, EmptyTripSigmaDays = 0 }),
        ];

        var settings = new RunSettings(WarmUpHours: 100 * Day, ObservationHours: 1000 * Day);
        const int runs = 20;

        using var csv = new StreamWriter(Path.Combine(outputDir, "verification.csv"));
        csv.WriteLine("variant,fleet,storage,dockHours,refineRate,unloadRate,throughput,supplyShare," +
                      "berthUtil,loadingMean,storageMean,queueMean,waitMean,tripMean,tripBalance,loadingBalance");
        Console.WriteLine($"Прогонів: {runs}, перехідний період {settings.WarmUpHours} год, " +
                          $"спостереження {settings.ObservationHours} год");
        Console.WriteLine($"{"Варіант",-28}{"тб/добу",9}{"постач.",9}{"док",8}{"навант.",9}{"сховище",9}" +
                          $"{"черга",8}{"очік.",9}{"рейс",9}{"рейс*",9}{"навант.*",9}");

        foreach (Variant v in variants)
        {
            RunResult[] r = Experiment.Replicate(v.Parameters, settings, runs);
            double Avg(Func<RunResult, double> f) => r.Average(f);

            double throughput = Avg(x => x.ThroughputTbPerDay);
            double payload = v.Parameters.PayloadPortions * v.Parameters.PortionTb;
            // Баланс потоків: за час рейсу кожен танкер доставляє один вантаж.
            double tripBalance = v.Parameters.FleetSize * payload / throughput * Day;
            // Формула Літтла для переходу «Навантаження».
            double loadingBalance = Avg(x => x.TankersUnloaded) / settings.ObservationHours
                                    * (v.Parameters.LoadingMinDays + v.Parameters.LoadingMaxDays) / 2 * Day;

            double[] row =
            [
                throughput, Avg(x => x.RefinerySupplyShare), Avg(x => x.BerthUtilization),
                Avg(x => x.LoadingTankers.Mean), Avg(x => x.StorageVolume.Mean), Avg(x => x.QueueLength.Mean),
                Avg(x => x.WaitingTime.Mean), Avg(x => x.RoundTripTime.Mean), tripBalance, loadingBalance,
            ];
            Console.WriteLine($"{v.Name,-28}{row[0],9:F2}{row[1],9:F4}{row[2],8:F4}{row[3],9:F3}{row[4],9:F2}" +
                              $"{row[5],8:F3}{row[6],9:F2}{row[7],9:F2}{row[8],9:F2}{row[9],9:F3}");
            csv.WriteLine($"{v.Name},{v.Parameters.FleetSize},{v.Parameters.StorageCapacityTb}," +
                          $"{v.Parameters.DockWorkingHours},{v.Parameters.RefineRateTbPerDay}," +
                          $"{v.Parameters.UnloadRateTbPerDay},{string.Join(",", row.Select(x => x.ToString("F4")))}");
        }

        CheckInvariants();
    }

    /// <summary>Перевірка інваріантів мережі в кожний момент подій протягом прогону.</summary>
    private static void CheckInvariants()
    {
        var p = new ModelParameters();
        long checks = Experiment.WithRestarts(7, seed => CheckInvariants(p, seed));
        Console.WriteLine($"Інваріанти мережі перевірено {checks} разів – порушень немає.");
    }

    private static long CheckInvariants(ModelParameters p, int seed)
    {
        var model = new TankerFleetModel(p, seed);
        long checks = 0;
        Action<double, double>? sampling = model.Simulator.Advancing;
        model.Simulator.Advancing = (from, to) =>
        {
            sampling?.Invoke(from, to);
            checks++;
            int berth = model.BerthFree.Tokens + model.AtBerth.Tokens
                        + model.Berthing.ActiveChannels + model.Departure.ActiveChannels;
            int volume = model.Storage.Tokens + model.FreeVolume.Tokens
                         + model.Crediting.ActiveChannels + model.Withdrawal.ActiveChannels;
            int intake = model.IntakeAllowed.Tokens + model.IntakeBlocked.Tokens
                         + model.BlockIntake.ActiveChannels + model.ResumeIntake.ActiveChannels;
            int supply = model.SupplyAllowed.Tokens + model.SupplyStopped.Tokens
                         + model.StopSupply.ActiveChannels + model.ResumeSupply.ActiveChannels;
            int oil = model.OilOnBoard.Tokens + model.Pumping.ActiveChannels + model.PortionPumped.Tokens
                      + model.Crediting.ActiveChannels + model.UnloadedFromTanker.Tokens;
            bool oilOk = oil == 0 || oil == p.PayloadPortions;
            if (model.TankersInNet != p.FleetSize || berth != 1 || volume != p.StorageCapacityPortions
                || intake != 1 || supply != 1 || !oilOk)
                throw new InvalidOperationException($"Порушено інваріант мережі в момент t = {from}.");
        };
        model.Run(1000 * Day);
        return checks;
    }
}
