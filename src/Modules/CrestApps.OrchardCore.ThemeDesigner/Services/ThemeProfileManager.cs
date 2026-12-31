using CrestApps.Core;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

internal sealed class ThemeProfileManager : IThemeProfileManager
{
    /// <summary>
    /// The longest name of a profile.
    /// </summary>
    public const int MaxNameLength = 100;

    private readonly ThemeDesignAccess _access;
    private readonly ThemeProfileStore _store;
    private readonly IClock _clock;
    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    public ThemeProfileManager(
        ThemeDesignAccess access,
        ThemeProfileStore store,
        IClock clock,
        IServiceProvider serviceProvider,
        IStringLocalizer<ThemeProfileManager> stringLocalizer)
    {
        _access = access;
        _store = store;
        _clock = clock;
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public Task<bool> CanDesignAsync(CancellationToken cancellationToken = default)
        => _access.CanDesignAsync();

    /// <inheritdoc />
    public async Task<IReadOnlyList<ThemeProfileSummary>> ListAsync(string search = null, CancellationToken cancellationToken = default)
    {
        if (!await _access.CanDesignAsync())
        {
            return [];
        }

        search = search?.Trim();

        var profiles = await _store.ListAsync(cancellationToken);
        var current = await FindCurrentAsync(profiles);
        var published = await _store.GetPublishedAsync(cancellationToken);
        var state = await _store.GetStateAsync(_access.UserId, cancellationToken);

        return profiles
            .Where(profile => string.IsNullOrEmpty(search) ||
                profile.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                profile.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)
            .Select(profile => Summarize(profile, published.ProfileId, state, current?.ProfileId))
            .OrderByDescending(profile => profile.IsPublished)
            .ThenBy(profile => profile.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <inheritdoc />
    public async Task<ThemeListPage<ThemeProfileSummary>> ListPageAsync(string search, int skip, int take, CancellationToken cancellationToken = default)
    {
        var profiles = await ListAsync(search, cancellationToken);

        return new ThemeListPage<ThemeProfileSummary>(profiles.Skip(skip).Take(take).ToArray(), profiles.Count);
    }

    /// <inheritdoc />
    public async Task<ThemeProfileSummary> GetPublishedSummaryAsync(CancellationToken cancellationToken = default)
        => (await _store.GetPublishedAsync(cancellationToken)).ProfileId is { Length: > 0 } profileId ? await GetSummaryAsync(profileId, cancellationToken) : null;

    /// <inheritdoc />
    public async Task<ThemeProfileSummary> GetSummaryAsync(string profileId, CancellationToken cancellationToken = default)
    {
        if (!await _access.CanDesignAsync() || await _store.FindAsync(profileId, cancellationToken) is not { } profile)
        {
            return null;
        }

        var state = await _store.GetStateAsync(_access.UserId, cancellationToken);

        return Summarize(profile, (await _store.GetPublishedAsync(cancellationToken)).ProfileId, state, state?.CurrentProfileId);
    }

    /// <inheritdoc />
    public async Task<ThemeProfile> GetAsync(string profileId, CancellationToken cancellationToken = default)
        => await _access.CanDesignAsync() ? Copy(await _store.FindAsync(profileId, cancellationToken)) : null;

    /// <inheritdoc />
    public async Task<ThemeProfile> GetCurrentAsync(CancellationToken cancellationToken = default)
    {
        if (!await _access.CanDesignAsync())
        {
            return null;
        }

        var state = await _store.GetStateAsync(_access.UserId, cancellationToken);

        return Copy(await _store.FindAsync(state?.CurrentProfileId, cancellationToken) ?? await FindCurrentAsync(await _store.ListAsync(cancellationToken)));
    }

    /// <inheritdoc />
    public Task<ThemeDesignResult> CreateAsync(string name, string description, CancellationToken cancellationToken = default)
        => AddAsync(name, description, [], null);

    /// <inheritdoc />
    public async Task<ThemeDesignResult> DuplicateAsync(string profileId, string name, string description, CancellationToken cancellationToken = default)
    {
        if (await _access.GetRefusalAsync() is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        if (await _store.FindAsync(profileId, cancellationToken) is not { } profile)
        {
            return NotFound();
        }

        return await AddAsync(name, description, profile.Items, profile.StarterDesign);
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> UpdateAsync(string profileId, string name, string description, CancellationToken cancellationToken = default)
    {
        if (await _access.GetRefusalAsync() is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        if (await _store.FindAsync(profileId, cancellationToken) is not { } profile)
        {
            return NotFound();
        }

        if (await CheckNameAsync(name, profileId, cancellationToken) is { } error)
        {
            return ThemeDesignResult.Failed(error);
        }

        profile.Name = name.Trim();
        profile.Description = Clean(description);

        await _store.SaveAsync(profile, cancellationToken);

        var published = await _store.GetPublishedAsync(cancellationToken);

        if (published.ProfileId == profileId && published.ProfileName != profile.Name)
        {
            await _store.RenamePublishedAsync(profile.Name, cancellationToken);
        }

        return ThemeDesignResult.Success(profileId);
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> DeleteAsync(string profileId, CancellationToken cancellationToken = default)
    {
        if (await _access.GetRefusalAsync() is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        if (await _store.FindAsync(profileId, cancellationToken) is not { } profile)
        {
            return NotFound();
        }

        if ((await _store.GetPublishedAsync(cancellationToken)).ProfileId == profileId)
        {
            return ThemeDesignResult.Failed(S["The site shows '{0}', so it can't be deleted. Publish another profile or unpublish this one first.", profile.Name]);
        }

        if (await _access.GetRefusalsAsync(profile.Items.Select(item => item.Kind)) is { Count: > 0 } refusals)
        {
            return ThemeDesignResult.Failed(refusals);
        }

        var context = new ThemeProfileChangingContext(new ThemeProfileContent(profile.Items), ThemeProfileContent.Empty, []);

        // Handlers find their way around the profiles with this service, so it can't ask for them up front.
        foreach (var handler in _serviceProvider.GetServices<IThemeProfileItemHandler>())
        {
            await handler.DeletingAsync(context, cancellationToken);
        }

        if (context.Errors.Count > 0)
        {
            return ThemeDesignResult.Failed(context.Errors.Distinct(StringComparer.Ordinal));
        }

        await _store.DeleteAsync(profile, cancellationToken);

        var state = await _store.GetStateAsync(_access.UserId, cancellationToken);

        if (state is not null)
        {
            await _store.SetStateAsync(
                _access.UserId,
                state.CurrentProfileId == profileId ? null : state.CurrentProfileId,
                state.PreviewProfileId == profileId ? null : state.PreviewProfileId, cancellationToken);
        }

        return ThemeDesignResult.Success();
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> SelectAsync(string profileId, CancellationToken cancellationToken = default)
    {
        if (await _access.GetRefusalAsync() is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        if (await _store.FindAsync(profileId, cancellationToken) is null)
        {
            return NotFound();
        }

        await _store.SetStateAsync(_access.UserId, profileId, (await _store.GetStateAsync(_access.UserId, cancellationToken))?.PreviewProfileId, cancellationToken);

        return ThemeDesignResult.Success(profileId);
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> SetPreviewAsync(string profileId, CancellationToken cancellationToken = default)
    {
        if (await _access.GetRefusalAsync() is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        if (!string.IsNullOrEmpty(profileId) && await _store.FindAsync(profileId, cancellationToken) is null)
        {
            return NotFound();
        }

        // Someone who looks at a profile is about to work on it.
        var preview = string.IsNullOrEmpty(profileId) ? null : profileId;
        await _store.SetStateAsync(_access.UserId, preview ?? (await _store.GetStateAsync(_access.UserId, cancellationToken))?.CurrentProfileId, preview, cancellationToken);

        return ThemeDesignResult.Success(preview);
    }

    /// <summary>
    /// Gets what the list shows of a profile.
    /// </summary>
    internal static ThemeProfileSummary Summarize(ThemeProfile profile, string publishedId, ThemeDesignUserState state, string currentId)
        => new()
        {
            ProfileId = profile.ProfileId,
            Name = profile.Name,
            Description = profile.Description,
            ItemCount = profile.Items.Count,
            IsPublished = publishedId == profile.ProfileId,
            HasUnpublishedChanges = profile.LastPublishedFingerprint is null || profile.LastPublishedFingerprint != profile.GetFingerprint(),
            LastPublishedUtc = profile.LastPublishedUtc,
            IsPreviewed = state?.PreviewProfileId == profile.ProfileId,
            IsCurrent = currentId == profile.ProfileId,
            ModifiedUtc = profile.ModifiedUtc,
            ModifiedBy = profile.ModifiedBy,
        };

    private async Task<ThemeDesignResult> AddAsync(string name, string description, IEnumerable<ThemeProfileItem> items, ThemeProfileStarterDesign starterDesign)
    {
        if (await _access.GetRefusalAsync() is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        if (await CheckNameAsync(name, null) is { } error)
        {
            return ThemeDesignResult.Failed(error);
        }

        var profile = new ThemeProfile
        {
            ProfileId = UniqueId.GenerateId(),
            Name = name.Trim(),
            Description = Clean(description),
            CreatedUtc = _clock.UtcNow,
            ModifiedUtc = _clock.UtcNow,
            ModifiedBy = _access.UserName,
            Revision = UniqueId.GenerateId(),
            StarterDesign = starterDesign,
        };

        foreach (var item in items)
        {
            var copy = item.Clone();
            copy.ItemId = UniqueId.GenerateId();
            copy.Revision = UniqueId.GenerateId();
            profile.Items.Add(copy);
            await _store.AddItemVersionAsync(profile.ProfileId, copy, ThemeProfileItemVersionSource.Copied);
        }

        await _store.SaveAsync(profile);
        await _store.SetStateAsync(_access.UserId, profile.ProfileId, (await _store.GetStateAsync(_access.UserId))?.PreviewProfileId);

        return ThemeDesignResult.Success(profile.ProfileId);
    }

    private async Task<ThemeProfile> FindCurrentAsync(IReadOnlyList<ThemeProfile> profiles)
    {
        var state = await _store.GetStateAsync(_access.UserId);
        var published = await _store.GetPublishedAsync();

        return profiles.FirstOrDefault(profile => profile.ProfileId == state?.CurrentProfileId) ??
            profiles.FirstOrDefault(profile => profile.ProfileId == published.ProfileId) ??
            profiles.MaxBy(profile => profile.ModifiedUtc);
    }

    /// <inheritdoc />
    public async Task<string> CheckNameAsync(string name, string profileId = null, CancellationToken cancellationToken = default)
    {
        name = name?.Trim();

        if (string.IsNullOrEmpty(name))
        {
            return S["Give the profile a name, such as Standard or Holiday."];
        }

        if (name.Length > MaxNameLength)
        {
            return S["A profile name can have up to {0} characters.", MaxNameLength];
        }

        return (await _store.ListAsync(cancellationToken)).Any(profile => profile.ProfileId != profileId && string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase))
            ? S["There is a profile named '{0}' already.", name]
            : null;
    }

    private ThemeDesignResult NotFound()
        => ThemeDesignResult.Failed(S["There is no such profile. Someone may have deleted it."]);

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ThemeProfile Copy(ThemeProfile profile)
        => profile is null ? null : new ThemeProfile
        {
            ProfileId = profile.ProfileId,
            Name = profile.Name,
            Description = profile.Description,
            Items = profile.Items.Select(item => item.Clone()).ToList(),
            CreatedUtc = profile.CreatedUtc,
            ModifiedUtc = profile.ModifiedUtc,
            ModifiedBy = profile.ModifiedBy,
            Revision = profile.Revision,
            LastPublishedVersionId = profile.LastPublishedVersionId,
            LastPublishedUtc = profile.LastPublishedUtc,
            LastPublishedFingerprint = profile.LastPublishedFingerprint,
            StarterDesign = profile.StarterDesign,
        };
}
