using CrestApps.OrchardCore.ContactCenter.Simulation;
using Xunit.Runner.InProc.SystemConsole;

if (args.Length == 0 || !SimulationCommands.IsCommand(args[0]))
{
    return await ConsoleRunner.Run(args);
}

using var stop = new CancellationTokenSource();

Console.CancelKeyPress += (_, pressed) =>
{
    pressed.Cancel = true;
    stop.Cancel();
};

return await SimulationCommands.RunAsync(args, Console.Out, stop.Token);
