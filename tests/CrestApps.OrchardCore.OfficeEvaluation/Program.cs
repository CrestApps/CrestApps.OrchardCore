using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Channels;
using CrestApps.OrchardCore.OfficeEvaluation.Campaigns;
using CrestApps.OrchardCore.OfficeEvaluation.Results;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;

namespace CrestApps.OrchardCore.OfficeEvaluation;

/// <summary>
/// Runs a campaign from the command line.
/// </summary>
internal static class Program
{
    private const string Usage = """
        Gives office tasks to the site's assistant and keeps what it did.

        run --model <file> --output <folder> --commit <commit>
            --tasks <id,id>         only these tasks
            --tasks-folder <folder> the tasks, when they are not the development tasks
            --runs <number>         how often every task is run (5)
            --workers <number>      how many sites work at once (1)
            --limit <dollars>       stops before another run once this is spent

        regrade --from <folder> --output <folder> --commit <commit>
            --tasks-folder <folder> grades the answers of a campaign again after the spellings of its tasks were corrected, into a
                                    new folder. What the assistant did keeps its findings.

        report --output <folder>    adds up a campaign again and writes its report
            --before <folder>       compares it with an earlier campaign

        With the output folder of a campaign that was stopped, it goes on with what is left, and does the runs again that were
        invalid. It ends with 0 only when every run counts, and writes the report each time.
        """;

    private static readonly string[] _runOptions = ["--model", "--output", "--commit", "--tasks", "--tasks-folder", "--runs", "--workers", "--limit"];
    private static readonly string[] _regradeOptions = ["--from", "--output", "--commit", "--tasks-folder"];
    private static readonly string[] _reportOptions = ["--output", "--before"];

    // A run is one line here, and every other letter than those of ASCII is escaped: not every console writes them.
    private static readonly JsonSerializerOptions _lineOptions = new(CampaignFolder.JsonOptions) { WriteIndented = false, Encoder = JavaScriptEncoder.Default };

    private static async Task<int> Main(string[] args)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        var areUnderstood = args.Length % 2 == 1;

        for (var i = 1; i + 1 < args.Length; i += 2)
        {
            areUnderstood &= options.TryAdd(args[i], args[i + 1]);
        }

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, press) =>
        {
            press.Cancel = true;
            stop.Cancel();
        };

        try
        {
            return await StartAsync(args.FirstOrDefault(), options, areUnderstood, stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // A worker is stopped by the same keys, and the campaign speaks for it.
            if (args[0] == "worker")
            {
                return 1;
            }

            Console.Error.WriteLine("Stopped. The same command goes on with what is left.");

            return 1;
        }
    }

    private static async Task<int> StartAsync(string command, Dictionary<string, string> options, bool areUnderstood, CancellationToken cancellationToken)
    {
        switch (command)
        {
            // A limit that is misspelled must not become no limit.
            case "run" when areUnderstood && options.Keys.All(_runOptions.Contains) && options.ContainsKey("--model") && options.ContainsKey("--output") && options.ContainsKey("--commit"):
                return await RunAsync(options, cancellationToken);

            case "regrade" when areUnderstood && options.Keys.All(_regradeOptions.Contains) && options.ContainsKey("--from") && options.ContainsKey("--output") && options.ContainsKey("--commit"):
                foreach (var run in CampaignRegrading.Regrade(new CampaignFolder(options["--from"]), new CampaignFolder(options["--output"]), OfficeTaskSet.Load(options.GetValueOrDefault("--tasks-folder")), options["--commit"]))
                {
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{run.Task} {run.Number}: {(run.Passed ? "passed" : run.Cause.ToString())}"));
                }

                Report(options["--output"]);

                return 0;

            case "report" when areUnderstood && options.Keys.All(_reportOptions.Contains) && options.ContainsKey("--output"):
                Report(options["--output"], options.GetValueOrDefault("--before"));

                return 0;

            case "worker":
                await WorkAsync(options, cancellationToken);

                return 0;

            default:
                Console.Error.WriteLine(Usage);

                return 2;
        }
    }

    private static async Task<int> RunAsync(Dictionary<string, string> options, CancellationToken cancellationToken)
    {
        var modelPath = options["--model"];
        var model = OfficeModel.Load(modelPath);
        var tasksFolder = options.GetValueOrDefault("--tasks-folder") ?? OfficeTaskSet.DevelopmentFolder;
        var set = OfficeTaskSet.Load(tasksFolder);
        // A comma for the decimals would be one for the thousands, and make the limit a hundred times as much.
        var limit = options.TryGetValue("--limit", out var dollars) ? decimal.Parse(dollars, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture) : (decimal?)null;
        var runs = int.Parse(options.GetValueOrDefault("--runs") ?? "5", NumberStyles.None, CultureInfo.InvariantCulture);
        var workers = int.Parse(options.GetValueOrDefault("--workers") ?? "1", NumberStyles.None, CultureInfo.InvariantCulture);
        var caps = new RunCaps();

        if (limit is not null && model.OutputPrice == 0m)
        {
            throw new InvalidOperationException($"The model '{model.Name}' has no prices, so a limit in dollars can't be kept.");
        }

        if (options.TryGetValue("--tasks", out var ids))
        {
            set = new OfficeTaskSet([.. ids.Split(',').Select(set.Find)], set.Rules);
        }

        var snapshotFolder = Directory.CreateTempSubdirectory("office-campaign-").FullName;

        try
        {
            CampaignDescription description;

            await using (var site = await OfficeSite.StartAsync(typeof(Program).Assembly, model: model, snapshotFolder: snapshotFolder))
            {
                if (await TaskNames.FindUnknownAsync(site, set) is { Count: > 0 } unknown)
                {
                    throw new InvalidOperationException(string.Join(Environment.NewLine, unknown));
                }

                description = await OfficeDefinitions.DescribeAsync(site, set, options["--commit"], runs, caps);
            }

            var folder = new CampaignFolder(options["--output"]);
            var campaign = new Campaign(folder, _ => Task.FromResult<IOfficeWorker>(OfficeWorkerProcess.Start(snapshotFolder, modelPath, tasksFolder, caps)))
            {
                Progress = run => Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{run.Task} {run.Number}: {(run.Passed ? "passed" : run.InvalidReason ?? run.Cause.ToString())} ({run.Seconds} s, {run.Cost:0.0000} USD)")),
            };
            // The folder of another campaign keeps its own report.
            folder.Open(description);

            CampaignEnd end;

            try
            {
                end = await campaign.RunAsync(description, workers, limit, cancellationToken);
            }
            catch
            {
                // A report of an earlier time would not fit the runs that are there now. What stopped the campaign says more
                // than why there is no report.
                try
                {
                    Report(options["--output"]);
                }
                catch (Exception exception)
                {
                    Console.Error.WriteLine($"There is no report: {exception.Message}");
                }

                throw;
            }

            Console.WriteLine($"{end}.");
            Report(options["--output"]);

            return end == CampaignEnd.Finished ? 0 : 1;
        }
        finally
        {
            Directory.Delete(snapshotFolder, recursive: true);
        }
    }

    private static void Report(string output, string before = null)
    {
        var folder = new CampaignFolder(output);
        var result = folder.ReadResult();
        folder.WriteReport(result, before is null ? null : CampaignComparison.Create(new CampaignFolder(before).ReadResult(), result));

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{result.Total.Done} of {result.Total.Tasks} tasks right every time, {result.Total.PassedRuns} of {result.Total.Runs} runs right, {result.Cost:0.0000} USD. {string.Join(" ", result.Obstacles)}"));
        Console.WriteLine($"The report is in {Path.Combine(output, "report.html")}.");
    }

    private static async Task WorkAsync(Dictionary<string, string> options, CancellationToken cancellationToken)
    {
        var set = OfficeTaskSet.Load(options["--tasks-folder"]);
        var site = await OfficeSite.OpenAsync(typeof(Program).Assembly, options["--snapshot"], model: OfficeModel.Load(options["--model"]));

        await using var worker = new OfficeWorker(site, set, JsonSerializer.Deserialize<RunCaps>(options["--caps"]))
        {
            Spent = cost => Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{OfficeWorkerProcess.CostPrefix}{cost}")),
            Waits = wait => Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{OfficeWorkerProcess.WaitPrefix}{wait.TotalSeconds}")),
        };

        // The campaign closes the input when it has nothing more to do, and also to break off the run that is going on.
        using var closed = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var requests = Channel.CreateUnbounded<string>();
        _ = Task.Run(() => ReadRequests(requests.Writer, closed), CancellationToken.None);

        try
        {
            await foreach (var line in requests.Reader.ReadAllAsync(cancellationToken))
            {
                var request = JsonSerializer.Deserialize<WorkerRequest>(line);
                var run = await worker.RunAsync(request.Task, request.Number, closed.Token);

                Console.WriteLine(OfficeWorkerProcess.LinePrefix + JsonSerializer.Serialize(run, _lineOptions));
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Nobody waits for the run any more.
        }
    }

    private static void ReadRequests(ChannelWriter<string> requests, CancellationTokenSource closed)
    {
        while (Console.In.ReadLine() is { } line)
        {
            requests.TryWrite(line);
        }

        requests.Complete();

        try
        {
            closed.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The worker was done.
        }
    }
}
