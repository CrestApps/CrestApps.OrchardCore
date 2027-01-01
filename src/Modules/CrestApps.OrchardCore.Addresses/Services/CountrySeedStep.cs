using CrestApps.OrchardCore.Addresses.Indexes;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Locking;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;
using OrchardCore.Title.Models;
using YesSql;

namespace CrestApps.OrchardCore.Addresses.Services;

/// <summary>
/// Seeds the canonical ISO 3166-1 country list as editable <c>Country</c> content items, so administrators can manage the
/// countries the site serves as content. It runs once the tables of every enabled feature exist, and saves each country on
/// its own, so a country a content handler of the site fails for doesn't cost the others.
/// </summary>
internal sealed class CountrySeedStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "Addresses.CountrySeed";

    private const string LockKey = "ADDRESSES_COUNTRY_SEED";

    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(15);

    // The first run holds up the requests that wait for the tenant's activation, which give up after 30 seconds. The list
    // takes a second or two; what is left on a very slow database is seeded in the background.
    private static readonly TimeSpan _maxRunTime = TimeSpan.FromSeconds(10);

    private readonly IDistributedLock _distributedLock;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CountrySeedStep"/> class.
    /// </summary>
    /// <param name="distributedLock">Keeps two processes from seeding the site at the same time.</param>
    /// <param name="logger">The logger a country that was not seeded is logged to.</param>
    /// <param name="timeProvider">Measures how long a run takes; the system's time when there is none.</param>
    public CountrySeedStep(
        IDistributedLock distributedLock,
        ILogger<CountrySeedStep> logger,
        TimeProvider timeProvider = null)
    {
        _distributedLock = distributedLock;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <summary>
    /// Runs the step now if it is pending, instead of waiting for the background task. It is part of the tenant's activation
    /// when the feature is enabled, so nothing that fails here gets out, and the step stays pending.
    /// </summary>
    /// <param name="services">The services of the scope.</param>
    /// <returns>A task.</returns>
    public static async Task RunNowAsync(IServiceProvider services)
    {
        var logger = services.GetRequiredService<ILogger<CountrySeedStep>>();

        try
        {
            // The scope saves the step's progress when it closes. One that activates the tenant would wait for this one.
            await ShellScope.UsingChildScopeAsync(
                scope => scope.ServiceProvider.GetRequiredService<ResumableSteps>().RunPendingAsync(
                    scope.ServiceProvider.GetServices<IResumableStep>().OfType<CountrySeedStep>(),
                    logger),
                activateShell: false);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The countries were not all seeded; the background task goes on with them.");
        }
    }

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var progress = CountrySeedProgress.Read(context);

        if (progress.RunsToSkip > 0)
        {
            progress.RunsToSkip--;
            progress.Write(context);

            return false;
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockWithoutWaitingAsync(LockKey, _lockExpiration);

        if (!locked)
        {
            // Another process is seeding the site. The next run finds its countries.
            return false;
        }

        await using var acquiredLock = locker;

        var countries = CountryProvider.GetCountries().ToDictionary(country => country.Code, StringComparer.Ordinal);
        var remaining = new Queue<string>(progress.Remaining);
        var started = _timeProvider.GetTimestamp();
        var seededAny = false;

        while (remaining.TryDequeue(out var code))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var result = countries.TryGetValue(code, out var country)
                ? await TrySeedAsync(country, cancellationToken)
                : SeedResult.Done;

            if (result == SeedResult.FeatureTurnedOff)
            {
                // Nothing failed. The country keeps its place for when the feature is turned on again.
                progress.Remaining = [code, .. remaining];
                progress.FailedRuns = seededAny ? 0 : progress.FailedRuns;
                progress.Write(context);

                return false;
            }

            if (result == SeedResult.Failed)
            {
                // The run stops here, so that a handler that fails for every country isn't called for the whole list each time.
                // The country goes last, so that one that keeps failing doesn't hold up the others.
                remaining.Enqueue(code);
                progress.Remaining = remaining;
                progress.Fail(seededAny);
                progress.Write(context);

                return false;
            }

            seededAny = true;

            if (remaining.Count > 0 && _timeProvider.GetElapsedTime(started) > _maxRunTime)
            {
                progress.Remaining = remaining;
                progress.FailedRuns = 0;
                progress.Write(context);

                return false;
            }
        }

        return true;
    }

    private async Task<SeedResult> TrySeedAsync(CountryInfo country, CancellationToken cancellationToken)
    {
        var result = SeedResult.Failed;

        try
        {
            // The first run is part of the tenant's activation, which a scope that activates the tenant would wait for.
            await ShellScope.UsingChildScopeAsync(
                async scope => result = await SeedAsync(scope.ServiceProvider, country, cancellationToken),
                activateShell: false);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Closing the scope runs what the content handlers left for later, which can fail after the country was saved.
            _logger.LogError(exception, "An error occurred while seeding the country '{CountryCode}'.", country.Code);
        }

        if (result == SeedResult.Failed)
        {
            _logger.LogError("The country '{CountryCode}' was not saved, and is tried again later. When a content handler of the site failed, the log has its error.", country.Code);
        }

        return result;
    }

    private async Task<SeedResult> SeedAsync(IServiceProvider services, CountryInfo country, CancellationToken cancellationToken)
    {
        // Turning the feature off gives the tenant new services, and a country made with those would not be indexed.
        if (!services.GetServices<IResumableStep>().OfType<CountrySeedStep>().Any())
        {
            return SeedResult.FeatureTurnedOff;
        }

        var session = services.GetRequiredService<ISession>();
        var countries = await session.QueryIndex<CountryIndex>().ListAsync(cancellationToken);

        if (countries.GetManagedCodes().Contains(country.Code))
        {
            return SeedResult.Done;
        }

        var contentManager = services.GetRequiredService<IContentManager>();
        var contentItem = await contentManager.NewAsync(AddressConstants.Country);

        contentItem.DisplayText = country.Name;
        contentItem.Alter<TitlePart>(part => part.Title = country.Name);
        contentItem.SetCountryCode(country.Code);

        if (!await contentManager.CreateAsync(contentItem, VersionOptions.Published))
        {
            _logger.LogWarning("The country '{CountryCode}' was not seeded, because a content handler of the site refused it.", country.Code);

            return SeedResult.Done;
        }

        // Someone may have added the country while the content handlers ran. Theirs stays, and this one is not saved. As when two
        // editors save one code at the same moment, a country that is being saved right now is not seen, and neither can one be
        // taken back that a content handler saved. The site then has two of them, and an administrator removes one.
        var added = await session.QueryIndex<CountryIndex>(index =>
                index.Code == country.Code &&
                index.ContentItemId != contentItem.ContentItemId &&
                (index.Latest || index.Published))
            .FirstOrDefaultAsync(cancellationToken);

        if (added is not null)
        {
            await session.CancelAsync();

            return SeedResult.Done;
        }

        await session.SaveChangesAsync(cancellationToken);

        // The content manager only logs the error of a content handler, and YesSql saves nothing of a session after a query of
        // it failed, without saying so. Only the saved row tells that the country is there.
        var saved = await session.QueryIndex<CountryIndex>(index => index.ContentItemId == contentItem.ContentItemId)
            .FirstOrDefaultAsync(cancellationToken);

        return saved is null ? SeedResult.Failed : SeedResult.Done;
    }

    private enum SeedResult
    {
        Done,
        Failed,
        FeatureTurnedOff,
    }
}
