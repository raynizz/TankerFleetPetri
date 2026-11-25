using System.Globalization;
using TankerFleet;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string command = args.Length > 0 ? args[0] : "base";
string outputDir = args.Length > 1 ? args[1] : "results";
Directory.CreateDirectory(outputDir);

switch (command)
{
    case "base": Reports.BaseRun(outputDir); break;
    case "protocol": Reports.Protocol(outputDir); break;
    case "verify": Reports.Verification(outputDir); break;
    case "transient": Reports.Transient(outputDir); break;
    case "runs": Reports.RunCount(outputDir); break;
    case "stats": Reports.Characteristics(outputDir); break;
    case "sweep": Reports.FleetSweep(outputDir); break;
    case "anova": Reports.Anova(outputDir); break;
    case "laws": Reports.Laws(outputDir); break;
    case "portion": Reports.PortionSensitivity(outputDir); break;
    case "net": Reports.NetDescription(outputDir); break;
    case "proposals": Reports.Proposals(outputDir); break;
    default:
        Console.Error.WriteLine($"Невідома команда: {command}");
        return 1;
}

// Облік прогонів, припинених через від'ємну затримку в переході
string aborts = $"Прогонів завершено: {Experiment.CompletedRuns}; припинено через від'ємну затримку " +
                $"й замінено: {Experiment.AbortedRuns}";
Console.WriteLine(aborts);
File.WriteAllText(Path.Combine(outputDir, $"aborts-{command}.txt"), aborts + Environment.NewLine);

return 0;
