using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;

/// <summary>
/// Adds the move of certificates and badges.
/// </summary>
public static class MoodleCertificateServiceCollectionExtensions
{
    /// <summary>
    /// Adds the certificates of the custom certificate plug-in, the badges, and the questions about both.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddMoodleCertificates(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services
            .AddMoodleMappingSection<MoodleCertificateSection>()
            .AddMoodleCertificateReader<MoodleCustomCertificateReader>()
            .AddMoodleCertificateReader<MoodleBadgeReader>();
    }

    /// <summary>
    /// Adds a kind of certificates, such as the ones of another plug-in: what people can receive, what they received, the
    /// questions about it and the comparison.
    /// </summary>
    /// <typeparam name="TReader">What understands its tables.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddMoodleCertificateReader<TReader>(this IServiceCollection services)
        where TReader : class, IMoodleCertificateReader
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<TReader>();

        return services
            .AddScoped<IMoodleCertificateReader>(provider => provider.GetRequiredService<TReader>())
            .AddScoped<IMoodleRecordCarrier>(provider => ActivatorUtilities.CreateInstance<MoodleCertificateTypeCarrier>(provider, provider.GetRequiredService<TReader>()))
            .AddScoped<IMoodleRecordCarrier>(provider => ActivatorUtilities.CreateInstance<MoodleCertificateCarrier>(provider, provider.GetRequiredService<TReader>()))
            .AddScoped<IMoodleRecordChecker>(provider => ActivatorUtilities.CreateInstance<MoodleCertificateChecker>(provider, provider.GetRequiredService<TReader>()));
    }
}
