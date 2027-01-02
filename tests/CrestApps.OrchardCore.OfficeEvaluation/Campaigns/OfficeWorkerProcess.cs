using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.OfficeEvaluation.Running;

namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// A worker in a process of its own, so that several run at once and a site that breaks takes nothing else with it. It reads
/// what to do from its input and writes each run on a line of its output.
/// </summary>
public sealed class OfficeWorkerProcess : IOfficeWorker
{
    /// <summary>
    /// What a line with a run starts with. The site writes its log to the same output.
    /// </summary>
    internal const string LinePrefix = "##office-run ";

    /// <summary>
    /// What a line with the cost of one call of the model starts with, so that it is known when the run breaks.
    /// </summary>
    internal const string CostPrefix = "##office-cost ";

    /// <summary>
    /// What stands before the seconds a run is going to wait for the provider.
    /// </summary>
    internal const string WaitPrefix = "##office-wait ";

    // The start of a site, and what a run does besides the work of the assistant.
    private static readonly TimeSpan _extraTime = TimeSpan.FromMinutes(6);

    // What a process may take to delete its copy of the site once there is nothing more to do.
    private static readonly TimeSpan _endTime = TimeSpan.FromSeconds(30);

    private readonly Process _process;
    private readonly TimeSpan _timeout;

    private OfficeWorkerProcess(Process process, TimeSpan timeout)
    {
        _process = process;
        _timeout = timeout;
    }

    /// <summary>
    /// Starts a worker. Its site opens with its first run.
    /// </summary>
    /// <param name="snapshotFolder">The snapshot every run starts from.</param>
    /// <param name="modelPath">The file of the model.</param>
    /// <param name="tasksFolder">The folder of the tasks.</param>
    /// <param name="caps">How much a run may use.</param>
    /// <returns>The worker.</returns>
    public static OfficeWorkerProcess Start(string snapshotFolder, string modelPath, string tasksFolder, RunCaps caps)
    {
        ArgumentException.ThrowIfNullOrEmpty(snapshotFolder);
        ArgumentException.ThrowIfNullOrEmpty(modelPath);
        ArgumentException.ThrowIfNullOrEmpty(tasksFolder);
        ArgumentNullException.ThrowIfNull(caps);

        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            ArgumentList =
            {
                typeof(OfficeWorkerProcess).Assembly.Location,
                "worker",
                "--snapshot", snapshotFolder,
                "--model", Path.GetFullPath(modelPath),
                "--tasks-folder", Path.GetFullPath(tasksFolder),
                "--caps", JsonSerializer.Serialize(caps),
            },
        };

        return new OfficeWorkerProcess(Process.Start(start), TimeSpan.FromMinutes(caps.Minutes) + _extraTime);
    }

    /// <inheritdoc/>
    public async Task<TaskRunRecord> RunAsync(string task, int number, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Reading from a process can't be broken off everywhere, and ends when the process does.
        using var timeout = new CancellationTokenSource(_timeout);
        var started = Stopwatch.GetTimestamp();
        var allowed = _timeout;
        await using var kill = timeout.Token.Register(Kill);

        // Without its input the process breaks the run off and deletes its site.
        await using var stop = cancellationToken.Register(() =>
        {
            timeout.CancelAfter(_endTime);
            CloseInput();
        });
        var spent = 0m;

        try
        {
            await _process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new WorkerRequest(task, number)).AsMemory(), CancellationToken.None);
            await _process.StandardInput.FlushAsync(CancellationToken.None);

            while (await _process.StandardOutput.ReadLineAsync(CancellationToken.None) is { } line)
            {
                if (line.StartsWith(CostPrefix, StringComparison.Ordinal))
                {
                    spent += decimal.Parse(line.AsSpan(CostPrefix.Length), CultureInfo.InvariantCulture);
                }
                else if (line.StartsWith(WaitPrefix, StringComparison.Ordinal) && !cancellationToken.IsCancellationRequested)
                {
                    // The run has its time without what it waits.
                    allowed += TimeSpan.FromSeconds(double.Parse(line.AsSpan(WaitPrefix.Length), CultureInfo.InvariantCulture));
                    var left = allowed - Stopwatch.GetElapsedTime(started);
                    timeout.CancelAfter(left > TimeSpan.Zero ? left : TimeSpan.Zero);
                }
                else if (line.StartsWith(LinePrefix, StringComparison.Ordinal))
                {
                    return JsonSerializer.Deserialize<TaskRunRecord>(line.AsSpan(LinePrefix.Length), CampaignFolder.JsonOptions);
                }
            }

            await _process.WaitForExitAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException && !timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new OfficeWorkerException(exception.Message, spent, exception);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // It was ended on purpose.
        }

        throw new OfficeWorkerException(
            cancellationToken.IsCancellationRequested ? "It was stopped."
                : timeout.IsCancellationRequested
                ? string.Create(CultureInfo.InvariantCulture, $"It gave no result in {allowed.TotalMinutes:0} minutes.")
                : string.Create(CultureInfo.InvariantCulture, $"It ended with the code {_process.ExitCode}."),
            spent);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (!_process.HasExited)
        {
            // Without anything more to do it ends by itself and deletes its site.
            CloseInput();

            using var timeout = new CancellationTokenSource(_endTime);
            await using var kill = timeout.Token.Register(Kill);

            while (await _process.StandardOutput.ReadLineAsync(CancellationToken.None) is not null)
            {
                // What it still writes has to be read, or it waits for that.
            }

            await _process.WaitForExitAsync(CancellationToken.None);
        }

        _process.Dispose();
    }

    private void CloseInput()
    {
        try
        {
            _process.StandardInput.Close();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            // It is gone already, or something is being written to it, which ends by itself.
        }
    }

    private void Kill()
    {
        try
        {
            _process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // It ended in the meantime.
        }
    }
}
