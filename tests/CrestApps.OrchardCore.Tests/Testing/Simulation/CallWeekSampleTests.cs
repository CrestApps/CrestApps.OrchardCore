using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.Tests.Testing.Simulation;

/// <summary>
/// Sample 1 of the kit's guide: callers and agents as events of the queue, without any service, over a simulated week. It is
/// right when as many callers wait as Erlang's formula says.
/// </summary>
public sealed class CallWeekSampleTests
{
    [Fact]
    public async Task AWeekOfCalls_MakesAsManyCallersWait_AsErlangSays()
    {
        // Arrange: a call every 20 seconds, 3 minutes of talk and 11 agents. Each of 20 weeks is one observation.
        var shares = new List<double>();
        var seed = new SimulationSeed(2027);

        // Act
        for (var week = 0; week < 20; week++)
        {
            shares.Add(await RunWeekAsync(seed.Derive(week), agents: 11, TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(3)));
        }

        // Assert
        var mean = shares.Average();
        var error = Math.Sqrt(shares.Sum(share => Math.Pow(share - mean, 2)) / (shares.Count - 1) / shares.Count);
        Assert.InRange(ErlangC(agents: 11, load: 9), mean - 3 * error, mean + 3 * error);
        Assert.InRange(error, 0, 0.01);
    }

    private static async Task<double> RunWeekAsync(SimulationSeed seed, int agents, TimeSpan between, TimeSpan talk)
    {
        var start = new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var queue = new SimulationQueue(start);
        var random = new SimulationRandom(seed);
        int free = agents, calls = 0, waited = 0, waiting = 0;

        void Arrive()
        {
            calls++;
            queue.Schedule(random.Stream("arrivals").NextExponential(between), "call comes in", Arrive);

            if (free > 0)
            {
                free--;
                Talk();
            }
            else
            {
                waiting++;
                waited++;
            }
        }

        void Talk()
            => queue.Schedule(random.Stream("talks").NextExponential(talk), "call ends", () =>
            {
                if (waiting > 0)
                {
                    waiting--;
                    Talk();
                }
                else
                {
                    free++;
                }
            });

        queue.Schedule(TimeSpan.Zero, "call comes in", Arrive);
        await queue.RunUntilAsync(start.AddDays(7), TestContext.Current.CancellationToken);

        return (double)waited / calls;
    }

    private static double ErlangC(int agents, double load)
    {
        // Erlang B grows one agent at a time, and C follows from it.
        var blocked = 1.0;

        for (var agent = 1; agent <= agents; agent++)
        {
            blocked = load * blocked / (agent + load * blocked);
        }

        return blocked / (1 - load / agents * (1 - blocked));
    }
}
