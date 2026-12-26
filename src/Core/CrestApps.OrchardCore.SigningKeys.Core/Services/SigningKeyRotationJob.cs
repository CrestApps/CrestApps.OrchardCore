using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.SigningKeys.Core.Services;

/// <summary>
/// Once a day, rotates the key of every registered key set that reached its rotation age.
/// </summary>
public sealed class SigningKeyRotationJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "SigningKeyRotation";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(1);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<SigningKeyRotationJob>("Signing key rotation");
        job.Description = LocalizationSource.Create<SigningKeyRotationJob>("Replaces the signing key of each key set (agentic commerce, external tools) when it reaches its rotation age.");
        job.Schedule = "17 3 * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var ring = serviceProvider.GetRequiredService<ISigningKeyRing>();
        var options = serviceProvider.GetRequiredService<IOptions<SigningKeyOptions>>().Value;
        var logger = serviceProvider.GetRequiredService<ILogger<SigningKeyRotationJob>>();

        foreach (var keySet in options.KeySets.Keys)
        {
            try
            {
                if (await ring.RotateIfDueAsync(keySet, cancellationToken))
                {
                    run.AddItems(1, "rotated");
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                run.ReportError(exception);
                logger.LogError(exception, "The signing key of the key set '{KeySet}' could not be rotated.", keySet);
            }
        }
    }
}
