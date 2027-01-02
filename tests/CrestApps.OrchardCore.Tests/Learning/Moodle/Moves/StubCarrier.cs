using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// What a stub carrier does, shared by every scope of a run.
/// </summary>
internal sealed class StubCarrierScript
{
    public string Kind { get; init; }

    public int Order { get; init; }

    public int Count { get; set; } = 10;

    // The numbers of the records that can't be carried, and throw.
    public HashSet<int> Broken { get; } = [];

    // Called before a batch is carried, with its first record.
    public Func<IServiceProvider, int, Task> Carrying { get; set; }

    // Whether the planning writes a document, which it must not.
    public bool WritesInPlan { get; set; }

    public ConcurrentQueue<int> Carried { get; } = new();
}

/// <summary>
/// A record a stub carrier made here.
/// </summary>
internal sealed class StubTarget
{
    public string SourceId { get; set; }
}

/// <summary>
/// A carrier that makes one document for every record.
/// </summary>
internal sealed class StubCarrier : IMoodleRecordCarrier
{
    private readonly StubCarrierScript _script;
    private readonly IServiceProvider _services;
    private readonly ISession _session;

    public StubCarrier(StubCarrierScript script, IServiceProvider services, ISession session)
    {
        _script = script;
        _services = services;
        _session = session;
    }

    public string Kind => _script.Kind;

    public int Order => _script.Order;

    public bool CanRead(IMoodleRecordSource source)
        => _script.Count >= 0;

    public async IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        for (var number = 1; number <= _script.Count; number++)
        {
            await Task.Yield();

            yield return new MoodleRecord(Kind, number.ToString(CultureInfo.InvariantCulture), new Dictionary<string, string> { ["value"] = "v" + number });
        }
    }

    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        if (_script.WritesInPlan)
        {
            await _session.SaveAsync(new StubTarget { SourceId = "planned" }, cancellationToken: cancellationToken);
        }

        var known = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);

        return
        [
            .. records.Select(record =>
            {
                var plan = new MoodleCarryPlan(record) { SourceHash = record.Get("value"), GroupId = "7" };

                return record.GetNumber("value") == -1 || int.Parse(record.Id, CultureInfo.InvariantCulture) % 5 == 0
                    ? plan.Skip("Fifth")
                    : plan.Compare(known.GetValueOrDefault(record.Id), "1");
            }),
        ];
    }

    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        if (_script.Carrying is { } carrying)
        {
            await carrying(_services, int.Parse(plans[0].Record.Id, CultureInfo.InvariantCulture));
        }

        foreach (var plan in plans.Where(plan => plan.IsWrite))
        {
            var number = int.Parse(plan.Record.Id, CultureInfo.InvariantCulture);

            if (_script.Broken.Contains(number))
            {
                throw new InvalidOperationException("The record is broken.");
            }

            await _session.SaveAsync(new StubTarget { SourceId = Kind + plan.Record.Id }, cancellationToken: cancellationToken);
            plan.Target = new RecordRef("Stub", Kind + plan.Record.Id);
            plan.TargetVersion = "1";
            _script.Carried.Enqueue(number);
        }
    }
}
