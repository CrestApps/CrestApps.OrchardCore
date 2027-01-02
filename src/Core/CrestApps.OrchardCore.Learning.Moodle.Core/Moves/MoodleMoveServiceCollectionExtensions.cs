using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.Data;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Registers the move from Moodle.
/// </summary>
public static class MoodleMoveServiceCollectionExtensions
{
    /// <summary>
    /// Adds the sources, the answers and the runs of moves from Moodle.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddMoodleMove(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(MoodleConstants.MoveCollectionName));
        services.AddIndexProvider<MoodleSourceIndexProvider>();
        services.AddIndexProvider<MoodleMappingIndexProvider>();
        services.AddIndexProvider<MoodleReviewIndexProvider>();
        services.AddIndexProvider<MoodleAcceptanceIndexProvider>();
        services.AddSingleton<MoodleSourceWorkspaces>();
        services.AddScoped<IMoodleSourceStore, MoodleSourceStore>();
        services.AddScoped<IMoodleSourceService, MoodleSourceService>();
        services.AddScoped<IMoodleMappingService, MoodleMappingService>();
        services.AddScoped<IMoodleRunStore, MoodleRunStore>();
        services.AddScoped<MoodleStages>();
        services.AddScoped<IMoodleRunService, MoodleRunService>();
        services.AddLeasedWorkQueue<MoodleRun>(options => options.CollectionName = MoodleConstants.MoveCollectionName);
        services.AddLeasedWorkRunner<MoodleRun, MoodleRunHandler>();
        services.AddOptions<LeasedWorkRunnerOptions<MoodleRun>>().Configure<IOptions<MoodleMoveOptions>>((runner, options) =>
        {
            // A run is one item that comes back for its next turn. The background task has other work to do in between.
            runner.MaxPerRun = 1;
            runner.Lease = options.Value.Lease;
            runner.WaitDelay = TimeSpan.Zero;
            runner.Backoff = LeasedWorkBackoff.Exponential(TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5));
        });
        services.AddScoped<MoodleLedgerText>();
        services.AddImportLedgerText<MoodleLedgerText>();
        services.AddScoped<IMoodleReviewService, MoodleReviewService>();
        services.AddScoped<IMoodleComparisonService, MoodleComparisonService>();
        services.AddScoped<MoodleComparisonText>();
        services.AddImportLedgerText<MoodleComparisonText>();
        services.AddScoped<MoodleReportText>();
        services.AddScoped<MoodleReportBuilder>();

        return services;
    }

    /// <summary>
    /// Gives every record nothing here takes yet an outcome. A carrier of one of these kinds is registered instead of it.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddMoodleUnmovedRecords(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services
            .AddUnmoved(MoodleTables.Groupings, MoodleStageOrder.CohortMembers)
            .AddUnmoved(MoodleTables.QuizAttempts, MoodleStageOrder.Attempts)
            .AddUnmoved(MoodleTables.PackageTracks, MoodleStageOrder.Attempts)
            .AddUnmoved(MoodleTables.Submissions, MoodleStageOrder.Attempts)
            .AddUnmoved(MoodleTables.SubmissionGrades, MoodleStageOrder.Attempts)
            .AddUnmoved(MoodleTables.FeedbackCompletions, MoodleStageOrder.Attempts)
            .AddUnmoved(MoodleTables.ChoiceAnswers, MoodleStageOrder.Attempts)
            .AddUnmoved(MoodleTables.CertificateIssues, MoodleStageOrder.Certificates)
            .AddUnmoved(MoodleTables.Badges, MoodleStageOrder.Certificates)
            .AddUnmoved(MoodleTables.CourseCompetencies, MoodleStageOrder.Competencies)
            .AddUnmoved(MoodleTables.CourseUserCompetencies, MoodleStageOrder.Competencies)
            .AddUnmoved(MoodleTables.ForumDiscussions, MoodleStageOrder.Archive)
            .AddUnmoved(MoodleTables.ForumPosts, MoodleStageOrder.Archive)
            .AddUnmoved(MoodleTables.GlossaryEntries, MoodleStageOrder.Archive);
    }

    /// <summary>
    /// Adds what carries one kind of record.
    /// </summary>
    /// <typeparam name="TCarrier">The carrier.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddMoodleRecordCarrier<TCarrier>(this IServiceCollection services)
        where TCarrier : class, IMoodleRecordCarrier
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IMoodleRecordCarrier, TCarrier>());

        return services;
    }

    /// <summary>
    /// Adds questions to the answers page.
    /// </summary>
    /// <typeparam name="TSection">The section.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddMoodleMappingSection<TSection>(this IServiceCollection services)
        where TSection : class, IMoodleMappingSection
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IMoodleMappingSection, TSection>());

        return services;
    }

    /// <summary>
    /// Adds what compares one kind of record with what is here.
    /// </summary>
    /// <typeparam name="TChecker">The checker.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddMoodleRecordChecker<TChecker>(this IServiceCollection services)
        where TChecker : class, IMoodleRecordChecker
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IMoodleRecordChecker, TChecker>());

        return services;
    }

    /// <summary>
    /// Adds the kinds of records a comparison counts and doesn't look at, as they stay in Moodle.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddMoodleUnmovedCheckers(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services
            .AddScoped<IMoodleRecordChecker>(_ => new MoodleUnmovedChecker(MoodleTables.QuizAttempts, MoodleStageOrder.Attempts))
            .AddScoped<IMoodleRecordChecker>(_ => new MoodleUnmovedChecker(MoodleTables.PackageTracks, MoodleStageOrder.Attempts))
            .AddScoped<IMoodleRecordChecker>(_ => new MoodleUnmovedChecker(MoodleTables.Submissions, MoodleStageOrder.Attempts))
            .AddScoped<IMoodleRecordChecker>(_ => new MoodleUnmovedChecker(MoodleTables.CertificateIssues, MoodleStageOrder.Certificates));
    }

    private static IServiceCollection AddUnmoved(this IServiceCollection services, string kind, int order)
        => services.AddScoped<IMoodleRecordCarrier>(_ => new MoodleUnmovedCarrier(kind, order));
}
