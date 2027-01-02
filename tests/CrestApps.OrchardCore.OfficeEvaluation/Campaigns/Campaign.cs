namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// Runs every task several times on a number of workers and keeps the results in a folder.
/// </summary>
/// <param name="folder">The folder. Runs in it that count are not done again.</param>
/// <param name="startWorker">Starts a worker. It is called once for each worker, and again when one broke.</param>
public sealed class Campaign(CampaignFolder folder, Func<CancellationToken, Task<IOfficeWorker>> startWorker)
{
    // A wrong key or a provider that is down makes every run invalid.
    private const int MostInvalidInARow = 6;

    private readonly Lock _lock = new();

    private Queue<(string Task, int Number)> _queue;
    private decimal _spent;
    private int _invalidInARow;
    private bool _leftInvalid;

    /// <summary>
    /// Gets or sets what is told about each run that is finished.
    /// </summary>
    public Action<TaskRunRecord> Progress { get; set; } = _ => { };

    /// <summary>
    /// Does the runs that are not finished yet.
    /// </summary>
    /// <param name="description">What the campaign is about.</param>
    /// <param name="workers">How many workers there are at once.</param>
    /// <param name="limit">The most the campaign may cost in US dollars with what it cost before, or <see langword="null"/>. Runs that have begun when it is reached are finished.</param>
    /// <param name="cancellationToken">The cancellation token. What is finished by then stays.</param>
    /// <returns>Why the campaign ended.</returns>
    public async Task<CampaignEnd> RunAsync(CampaignDescription description, int workers = 1, decimal? limit = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(description);
        ArgumentOutOfRangeException.ThrowIfLessThan(workers, 1);

        folder.Open(description);

        // What said nothing about the assistant, such as every run with a wrong key, is done again and stays beside the new run.
        foreach (var invalid in folder.ReadRuns().Where(run => run.Status == RunStatus.Invalid))
        {
            folder.AddRepeated(invalid);
        }

        var finished = folder.ReadRuns();
        var known = finished.Select(run => (run.Task, run.Number)).ToHashSet();

        // Every task once, then every task again: a campaign that is stopped has as much of each.
        _queue = new(Enumerable.Range(1, description.Runs).SelectMany(number => description.Tasks.Keys.Order(StringComparer.Ordinal).Select(task => (task, number))).Where(run => !known.Contains(run)));
        _spent = finished.Concat(folder.ReadRepeatedRuns()).Sum(run => run.Cost);
        _invalidInARow = 0;
        _leftInvalid = false;

        await Task.WhenAll(Enumerable.Range(0, Math.Min(workers, _queue.Count)).Select(_ => WorkAsync(limit, cancellationToken)));
        cancellationToken.ThrowIfCancellationRequested();

        if (_queue.Count > 0)
        {
            return _invalidInARow >= MostInvalidInARow ? CampaignEnd.GaveUp : CampaignEnd.ReachedLimit;
        }

        return _leftInvalid ? CampaignEnd.LeftInvalid : CampaignEnd.Finished;
    }

    private async Task WorkAsync(decimal? limit, CancellationToken cancellationToken)
    {
        // The workers start side by side.
        await Task.Yield();

        IOfficeWorker worker = null;

        try
        {
            while (TryTake(limit, out var next))
            {
                TaskRunRecord run = null;

                // A run that says nothing about the assistant is done once more.
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    if (run is not null)
                    {
                        folder.AddRepeated(run);
                    }

                    try
                    {
                        worker ??= await startWorker(cancellationToken);
                        run = await worker.RunAsync(next.Task, next.Number, cancellationToken);
                    }
                    catch (OfficeWorkerException exception) when (cancellationToken.IsCancellationRequested)
                    {
                        // The run is done again from the start, and the money is spent.
                        folder.AddRepeated(new TaskRunRecord { Task = next.Task, Number = next.Number, Status = RunStatus.Stopped, InvalidReason = exception.Message, Cost = exception.Cost });

                        return;
                    }
                    catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                    {
                        run = TaskRunRecord.CreateInvalid(next.Task, next.Number, $"The worker broke: {exception.Message}") with { Cost = (exception as OfficeWorkerException)?.Cost ?? 0m };
                        await EndAsync(worker);
                        worker = null;
                    }

                    lock (_lock)
                    {
                        _spent += run.Cost;
                    }

                    if (run.Status == RunStatus.Graded)
                    {
                        break;
                    }
                }

                folder.Add(run);

                lock (_lock)
                {
                    _invalidInARow = run.Status == RunStatus.Invalid ? _invalidInARow + 1 : 0;
                    _leftInvalid |= run.Status == RunStatus.Invalid;
                }

                Progress(run);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The run that was going on is not finished, and is done when the campaign goes on.
        }
        finally
        {
            await EndAsync(worker);
        }
    }

    private bool TryTake(decimal? limit, out (string Task, int Number) next)
    {
        lock (_lock)
        {
            next = default;

            return _spent < (limit ?? decimal.MaxValue) && _invalidInARow < MostInvalidInARow && _queue.TryDequeue(out next);
        }
    }

    // A worker that broke may not end well either, and that says nothing more.
    private static async Task EndAsync(IOfficeWorker worker)
    {
        try
        {
            if (worker is not null)
            {
                await worker.DisposeAsync();
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or TimeoutException)
        {
            Console.Error.WriteLine($"A worker did not end well: {exception.Message}");
        }
    }
}
