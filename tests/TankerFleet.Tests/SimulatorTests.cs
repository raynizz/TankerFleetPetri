using PetriSim;

namespace TankerFleet.Tests;

public class SimulatorTests
{
    [Fact]
    public void TimedTransitionMovesTokenAfterDelay()
    {
        var net = new PetriNet();
        Place source = net.AddPlace("A", 1);
        Place target = net.AddPlace("B");
        net.AddTransition("T", 5).Input(source).Output(target);
        var simulator = new Simulator(net, seed: 1);

        simulator.Run(4.9);
        Assert.Equal(0, source.Tokens);
        Assert.Equal(0, target.Tokens);

        simulator.Run(5.0);
        Assert.Equal(1, target.Tokens);
    }

    [Fact]
    public void MultichannelTransitionServesAllTokensInParallel()
    {
        var net = new PetriNet();
        Place source = net.AddPlace("A", 4);
        Place target = net.AddPlace("B");
        Transition transition = net.AddTransition("T", 3).Input(source).Output(target);
        var simulator = new Simulator(net, seed: 1);

        simulator.Run(1);
        Assert.Equal(4, transition.ActiveChannels);
        simulator.Run(3);
        Assert.Equal(4, target.Tokens);
    }

    [Fact]
    public void InformationalArcChecksButKeepsTokens()
    {
        var net = new PetriNet();
        Place source = net.AddPlace("A", 3);
        Place condition = net.AddPlace("C", 2);
        Place target = net.AddPlace("B");
        net.AddTransition("T", 1).Input(source).Info(condition, 2).Output(target);
        var simulator = new Simulator(net, seed: 1);

        simulator.Run(10);
        Assert.Equal(3, target.Tokens);
        Assert.Equal(2, condition.Tokens);
    }

    [Fact]
    public void HigherPriorityTransitionWinsConflict()
    {
        var net = new PetriNet();
        Place source = net.AddPlace("A", 10);
        Place low = net.AddPlace("Low");
        Place high = net.AddPlace("High");
        net.AddTransition("TLow").Input(source).Output(low);
        net.AddTransition("THigh", priority: 1).Input(source).Output(high);
        var simulator = new Simulator(net, seed: 1);

        simulator.Run(1);
        Assert.Equal(10, high.Tokens);
        Assert.Equal(0, low.Tokens);
    }

    [Fact]
    public void EqualPriorityConflictFollowsProbabilities()
    {
        var net = new PetriNet();
        Place source = net.AddPlace("A", 20_000);
        Place first = net.AddPlace("First");
        Place second = net.AddPlace("Second");
        net.AddTransition("T1", probability: 0.25).Input(source).Output(first);
        net.AddTransition("T2", probability: 0.75).Input(source).Output(second);
        var simulator = new Simulator(net, seed: 3);

        simulator.Run(1);
        Assert.InRange(first.Tokens / 20_000.0, 0.23, 0.27);
    }

    /// <summary>Система M/M/1: середня довжина черги ρ²/(1 − ρ), завантаження ρ.</summary>
    [Fact]
    public void SingleServerQueueMatchesAnalyticalValues()
    {
        var net = new PetriNet();
        Place generator = net.AddPlace("Генератор", 1);
        Place queue = net.AddPlace("Черга");
        Place server = net.AddPlace("Пристрій вільний", 1);
        Place done = net.AddPlace("Обслужено");
        net.AddTransition("Надходження", new ExponentialDelay(2.0))
            .Input(generator).Output(generator).Output(queue);
        Transition service = net.AddTransition("Обслуговування", new ExponentialDelay(1.2))
            .Input(queue).Input(server).Output(server).Output(done);
        var simulator = new Simulator(net, seed: 11);

        simulator.Run(2_000_000);

        const double rho = 1.2 / 2.0;
        Assert.InRange(service.Stat.Mean, rho - 0.01, rho + 0.01);
        Assert.InRange(queue.Stat.Mean, 0.9 * rho * rho / (1 - rho), 1.1 * rho * rho / (1 - rho));
    }

    [Fact]
    public void MarkerKeepsItsStampsAlongThePath()
    {
        var net = new PetriNet();
        Place a = net.AddPlace("A", 1, tracked: true);
        Place b = net.AddPlace("B", tracked: true);
        Place c = net.AddPlace("C", tracked: true);
        Transition first = net.AddTransition("T1", 2).Input(a).Output(b);
        Transition second = net.AddTransition("T2", 3).Input(b).Output(c);
        double measured = 0;
        first.Entered = (now, marker) => marker!.Stamps["start"] = now;
        second.Exited = (now, marker) => measured = now - marker!.Stamps["start"];
        var simulator = new Simulator(net, seed: 1);

        simulator.Run(10);
        Assert.Equal(5, measured, precision: 9);
    }

    [Fact]
    public void NegativeDelayStopsSimulation()
    {
        var net = new PetriNet();
        Place source = net.AddPlace("A", 1);
        Place target = net.AddPlace("B");
        net.AddTransition("T", new FixedDelay(-1)).Input(source).Output(target);
        var simulator = new Simulator(net, seed: 1);

        var error = Assert.Throws<NegativeDelayException>(() => simulator.Run(10));
        Assert.Equal("T", error.Transition);
        Assert.Equal(0, target.Tokens);
    }
}
