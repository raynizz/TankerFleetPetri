namespace PetriSim;

/// <summary>
/// Генератор часової затримки переходу дав від'ємне значення. Продовжувати імітацію не можна:
/// подія мала б відбутися в момент часу, що вже минув.
/// </summary>
public sealed class NegativeDelayException(string transition, double delay, double time)
    : InvalidOperationException(
        $"Імітацію припинено: перехід «{transition}» отримав від'ємну затримку {delay:F4} у момент t = {time:F4}.")
{
    public string Transition { get; } = transition;
    public double Delay { get; } = delay;
    public double Time { get; } = time;
}
