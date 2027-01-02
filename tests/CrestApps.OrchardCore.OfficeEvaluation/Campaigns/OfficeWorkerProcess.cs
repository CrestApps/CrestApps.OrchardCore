using System.Diagnostics;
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

    // The start of a site, and what a run does besides the work of the assistant.
    private static readonly TimeSpan _extraTime = TimeSpan.FromMinutes(6);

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
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);

        try
        {
            await _process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new WorkerRequest(task, number)).AsMemory(), timeout.Token);
            await _process.StandardInput.FlushAsync(timeout.Token);

            while (await _process.StandardOutput.ReadLineAsync(timeout.Token) is { } line)
            {
                if (line.StartsWith(LinePrefix, StringComparison.Ordinal))
                {
                    return JsonSerializer.Deserialize<TaskRunRecord>(line.AsSpan(LinePrefix.Length), CampaignFolder.JsonOptions);
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The worker gave no result in {_timeout.TotalMinutes:0} minutes.");
        }

        await _process.WaitForExitAsync(cancellationToken);

        throw new InvalidOperationException($"The worker ended with the code {_process.ExitCode}.");
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (!_process.HasExited)
        {
            // Without anything more to do it ends by itself and deletes its site.
            _process.StandardInput.Close();

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

            try
            {
                while (await _process.StandardOutput.ReadLineAsync(timeout.Token) is not null)
                {
                    // What it still writes has to be read, or it waits for that.
                }

                await _process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                _process.Kill(entireProcessTree: true);
            }
        }

        _process.Dispose();
    }
}
