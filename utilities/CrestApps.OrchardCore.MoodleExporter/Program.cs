using CrestApps.OrchardCore.MoodleExporter;
using CrestApps.OrchardCore.MoodleExporter.Configuration;
using CrestApps.OrchardCore.MoodleExporter.Running;

using var stop = new CancellationTokenSource();

Console.CancelKeyPress += (_, pressed) =>
{
    // The first time it stops between two steps; the second time the system ends it.
    pressed.Cancel = !stop.IsCancellationRequested;
    stop.Cancel();
};

try
{
    var options = ExporterOptions.Parse(args.Length == 0 ? ["--help"] : args);

    if (options.Has("--help"))
    {
        Console.Out.WriteLine(ExporterOptions.Help);

        return 0;
    }

    return await new ExportRunner(options, new SystemConsole(), TimeProvider.System).RunAsync(stop.Token) ? 0 : 2;
}
catch (ExporterException exception)
{
    await Console.Error.WriteLineAsync(exception.Message);

    return 1;
}
catch (OperationCanceledException)
{
    await Console.Error.WriteLineAsync("Stopped. Run the same command again to go on.");

    return 130;
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Data.Common.DbException)
{
    await Console.Error.WriteLineAsync($"{exception.Message} Run the same command again to go on.");

    return 1;
}
