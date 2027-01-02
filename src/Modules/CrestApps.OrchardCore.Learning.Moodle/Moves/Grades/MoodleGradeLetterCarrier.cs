using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Assessments.Core.Services;
using CrestApps.OrchardCore.Learning.Assessments.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// Makes a grade scale of the letters a course of Moodle gives. Courses with the same letters share one.
/// </summary>
internal sealed class MoodleGradeLetterCarrier : IMoodleRecordCarrier
{
    private const int IdLength = 26;

    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleGradeLetterCarrier"/> class.
    /// </summary>
    /// <param name="services">The services, as the grade scales come with a feature that can be off.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleGradeLetterCarrier(IServiceProvider services, IStringLocalizer<MoodleGradeLetterCarrier> stringLocalizer)
    {
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Kind => MoodleTables.GradeLetters;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.GradeScales;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var store = _services.GetService<GradeScaleStore>();
        var scales = await GetScalesAsync(context.Source);
        var entries = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);
        var courses = await context.FindTargetsAsync(MoodleTables.Courses, records.Select(record => record.Get("courseid")), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var plan = new MoodleCarryPlan(record) { GroupId = record.Get("courseid"), Label = record.Get("letter") };

            plans.Add(plan);

            if (!MoodleCarryContext.HasParent(plan, courses, record.Get("courseid"), MoodleReasons.ParentNotBrought, out _))
            {
                continue;
            }

            if (store is null)
            {
                plan.Skip(MoodleReasons.FeatureOff, S["Learning gradebook"].Value);

                continue;
            }

            var scale = scales[record.Get("courseid")];
            var existing = await store.FindByIdAsync(scale.ItemId, cancellationToken);
            var entry = entries.GetValueOrDefault(record.Id);

            plan.Target = new RecordRef(MoodleTargetKinds.GradeScale, scale.ItemId);
            plan.SourceHash = MoodleHash.Of(scale.ItemId);
            plan.State = scale;

            // The id of a scale comes from its letters, so other letters make another scale and never change one.
            plan.Settle(existing is not null ? ImportOutcome.Unchanged : entry?.Target.Id == scale.ItemId ? ImportOutcome.Conflict : ImportOutcome.Created, existing is null && entry?.Target.Id == scale.ItemId ? MoodleReasons.DeletedHere : null);
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var scale in plans.Where(plan => plan.IsWrite).Select(plan => (GradeScale)plan.State).DistinctBy(scale => scale.ItemId))
        {
            var store = _services.GetRequiredService<GradeScaleStore>();

            var name = scale.Name;

            // Two courses can have other letters under one name.
            for (var number = 2; await store.FindByNameAsync(scale.Name, cancellationToken) is not null; number++)
            {
                scale.Name = $"{name} {number.ToString(CultureInfo.InvariantCulture)}";
            }

            await store.CreateAsync(scale, cancellationToken);
        }
    }

    private Task<Dictionary<string, GradeScale>> GetScalesAsync(IMoodleRecordSource source)
        => source.RememberAsync("letters", ReadAsync);

    private async Task<Dictionary<string, GradeScale>> ReadAsync(IMoodleRecordSource source)
    {
        var letters = new List<(string CourseId, GradeBand Band)>();
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var books = await MoodleGradeBooks.GetAsync(source);

        await foreach (var course in source.ReadAsync(MoodleTables.Courses))
        {
            names.TryAdd(course.Id, course.Get("fullname") ?? course.Get("shortname"));
        }

        await foreach (var record in source.ReadAsync(MoodleTables.GradeLetters))
        {
            letters.Add((record.Get("courseid"), new GradeBand { MinPercent = record.GetDecimal("lowerboundary") ?? 0, Label = record.Get("letter") }));
        }

        var scales = new Dictionary<string, GradeScale>(StringComparer.Ordinal);

        foreach (var course in letters.GroupBy(pair => pair.CourseId ?? string.Empty, StringComparer.Ordinal))
        {
            var passPercent = books.GetItems(course.Key).FirstOrDefault(item => item.IsCourse)?.PassPercent;
            var bands = course.Select(pair => pair.Band).OrderByDescending(band => band.MinPercent).ToList();

            foreach (var band in bands)
            {
                // Without a grade to pass, only the letter at the bottom is one that does not.
                band.Passing = passPercent is { } needed ? band.MinPercent >= needed : band.MinPercent > 0;
            }

            scales[course.Key] = new GradeScale
            {
                ItemId = MoodleHash.Of([source.SiteKey, .. bands.SelectMany(band => (string[])[band.MinPercent.ToString(CultureInfo.InvariantCulture), band.Label, band.Passing ? "1" : "0"])])[..IdLength],
                Name = S["Letters of {0}", names.GetValueOrDefault(course.Key)].Value,
                Bands = bands,
            };
        }

        return scales;
    }
}
