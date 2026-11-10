using PetriSim;

namespace TankerFleet;

public static partial class Reports
{
    /// <summary>Опис мережі Петрі у вигляді рядків таблиць LaTeX для пояснювальної записки.</summary>
    public static void NetDescription(string outputDir)
    {
        var model = new TankerFleetModel(new ModelParameters(), seed: 1);
        PetriNet net = model.Net;
        string P(Place place) => $"$P_{{{net.Places.ToList().IndexOf(place) + 1}}}$";

        using (var places = new StreamWriter(Path.Combine(outputDir, "net-places.tex")))
            foreach (Place place in net.Places)
                places.WriteLine($"{P(place)} & {place.Name} & {place.Tokens} \\\\ \\hline");

        using (var transitions = new StreamWriter(Path.Combine(outputDir, "net-transitions.tex")))
            for (int i = 0; i < net.Transitions.Count; i++)
            {
                Transition t = net.Transitions[i];
                transitions.WriteLine($"$T_{{{i + 1}}}$ & {t.Name} & {t.Delay.Notation} & {t.Priority} & " +
                                      $"{t.Probability:0.0} \\\\ \\hline");
            }

        using var arcs = new StreamWriter(Path.Combine(outputDir, "net-arcs.tex"));
        for (int i = 0; i < net.Transitions.Count; i++)
        {
            Transition t = net.Transitions[i];
            string Arc(Place place, int k, bool info) =>
                P(place) + (k > 1 ? $"\\,({k})" : "") + (info ? "\\,інф." : "");
            string inputs = string.Join(", ", t.Inputs.Select(a => Arc(a.Place, a.Multiplicity, a.Informational)));
            string outputs = string.Join(", ", t.Outputs.Select(a => Arc(a.Place, a.Multiplicity, false)));
            arcs.WriteLine($"$T_{{{i + 1}}}$ & {t.Name} & {inputs} & {outputs} \\\\ \\hline");
        }
    }
}
