using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// Adds the move of what is kept in the archive.
/// </summary>
internal static class MoodleArchiveMoveServiceCollectionExtensions
{
    /// <summary>
    /// Adds the move of what is kept in the archive.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddMoodleArchiveMove(this IServiceCollection services)
        => services
            .AddScoped<MoodleArchiveBuilder>()
            .AddMoodleMappingSection<MoodleArchiveSection>()
            .AddReader<MoodleActivityArchiveReader>()
            .AddReader<MoodleForumArchiveReader>()
            .AddReader<MoodleGlossaryArchiveReader>()
            .AddReader<MoodleWikiArchiveReader>()
            .AddReader<MoodleDatabaseArchiveReader>()
            .AddScoped<IMoodleRecordCarrier>(_ => new MoodleUnmovedCarrier(MoodleTables.Comments, MoodleStageOrder.Archive, MoodleArchiveRows.IsLoose));

    private static IServiceCollection AddReader<TReader>(this IServiceCollection services)
        where TReader : class, IMoodleArchiveReader
        => services
            .AddSingleton<TReader>()
            .AddSingleton<IMoodleArchiveReader>(provider => provider.GetRequiredService<TReader>())
            .AddScoped<IMoodleRecordCarrier>(provider => ActivatorUtilities.CreateInstance<MoodleArchiveCarrier>(provider, provider.GetRequiredService<TReader>()))
            .AddScoped<IMoodleRecordChecker>(provider => ActivatorUtilities.CreateInstance<MoodleArchiveChecker>(provider, provider.GetRequiredService<TReader>()));
}
