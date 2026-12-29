using CrestApps.Core;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Services;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.Extensions.Localization;
using OrchardCore.Documents;
using OrchardCore.Modules;
using OrchardCore.Templates.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The signed-in user's theme draft over Orchard Core's front-end and admin templates and the site resources.
/// </summary>
internal sealed class ThemeDesignDraftService : IThemeDesignDraftService
{
    /// <summary>
    /// The most changes one draft may hold.
    /// </summary>
    public const int MaxChanges = 200;

    private readonly ThemeDesignAccess _access;
    private readonly ThemeDesignDraftStore _draftStore;
    private readonly ThemeDesignLiveItems _liveItems;
    private readonly ThemeDesignChecks _checks;
    private readonly IDocumentManager<TemplatesDocument> _templatesManager;
    private readonly IDocumentManager<AdminTemplatesDocument> _adminTemplatesManager;
    private readonly IDocumentManager<DictionaryDocument<SiteResource>> _resourcesDocumentManager;
    private readonly SiteResourceValidator _resourceValidator;
    private readonly ISiteResourceService _siteResourceService;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public ThemeDesignDraftService(
        ThemeDesignAccess access,
        ThemeDesignDraftStore draftStore,
        ThemeDesignLiveItems liveItems,
        ThemeDesignChecks checks,
        IDocumentManager<TemplatesDocument> templatesManager,
        IDocumentManager<AdminTemplatesDocument> adminTemplatesManager,
        IDocumentManager<DictionaryDocument<SiteResource>> resourcesDocumentManager,
        SiteResourceValidator resourceValidator,
        ISiteResourceService siteResourceService,
        IClock clock,
        IStringLocalizer<ThemeDesignDraftService> stringLocalizer)
    {
        _access = access;
        _draftStore = draftStore;
        _liveItems = liveItems;
        _checks = checks;
        _templatesManager = templatesManager;
        _adminTemplatesManager = adminTemplatesManager;
        _resourcesDocumentManager = resourcesDocumentManager;
        _resourceValidator = resourceValidator;
        _siteResourceService = siteResourceService;
        _clock = clock;
        S = stringLocalizer;
    }

    private string UserId
        => _access.UserId;

    /// <inheritdoc />
    public Task<ThemeDesignDraft> GetDraftAsync()
        => _draftStore.GetAsync(UserId);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ThemeDesignChange>> GetChangesAsync()
    {
        var draft = await GetDraftAsync();

        if (draft is null)
        {
            return [];
        }

        var siteTemplates = await _templatesManager.GetOrCreateImmutableAsync();
        var adminTemplates = await _adminTemplatesManager.GetOrCreateImmutableAsync();
        var resources = await _resourcesDocumentManager.GetOrCreateImmutableAsync();

        var changes = draft.Templates.Select(template => new ThemeDesignChange
        {
            Kind = ThemeDesignChange.GetKind(template.Scope),
            Name = template.Name,
            ModifiedUtc = template.ModifiedUtc,
            Status = GetStatus(template.Removed, (template.Scope == ThemeDesignScope.Admin ? adminTemplates : siteTemplates).Templates.ContainsKey(template.Name)),
        }).Concat(draft.Resources.Select(resource => new ThemeDesignChange
        {
            Kind = ThemeDesignChangeKind.SiteResource,
            Name = resource.Name,
            ModifiedUtc = resource.ModifiedUtc,
            Status = GetStatus(resource.Removed, FindPublishedResource(resources, resource.Name) is not null),
        }));

        return changes
            .OrderBy(change => change.Kind)
            .ThenBy(change => change.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ShapeTemplateSummary>> ListTemplatesAsync(ThemeDesignScope scope)
    {
        if (!await _access.CanManageAsync(ThemeDesignChange.GetKind(scope)))
        {
            return [];
        }

        var published = await GetPublishedTemplatesAsync(scope);
        var draft = await GetDraftAsync();
        var summaries = new Dictionary<string, ShapeTemplateSummary>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, template) in published.Templates)
        {
            summaries[name] = new ShapeTemplateSummary
            {
                Scope = scope,
                Name = name,
                Description = template.Description,
                Published = true,
                Length = template.Content?.Length ?? 0,
            };
        }

        foreach (var change in draft?.Templates.Where(template => template.Scope == scope) ?? [])
        {
            var exists = summaries.TryGetValue(change.Name, out var summary);

            summary ??= new ShapeTemplateSummary { Scope = scope, Name = change.Name };
            summary.DraftStatus = GetStatus(change.Removed, exists);

            if (!change.Removed)
            {
                summary.Description = change.Description ?? summary.Description;
                summary.Length = change.Content?.Length ?? 0;
            }

            summaries[change.Name] = summary;
        }

        return summaries.Values
            .OrderBy(summary => summary.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <inheritdoc />
    public async Task<ShapeTemplateDetails> GetTemplateAsync(ThemeDesignScope scope, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !await _access.CanManageAsync(ThemeDesignChange.GetKind(scope)))
        {
            return null;
        }

        var published = await GetPublishedTemplatesAsync(scope);
        var change = (await GetDraftAsync())?.FindTemplate(scope, name);
        published.Templates.TryGetValue(name, out var template);

        if (template is null && change is null)
        {
            return null;
        }

        return new ShapeTemplateDetails
        {
            Scope = scope,
            Name = change?.Name ?? name,
            PublishedContent = template?.Content,
            PublishedDescription = template?.Description,
            DraftContent = change is { Removed: false } ? change.Content : null,
            DraftDescription = change is { Removed: false } ? change.Description : null,
            DraftStatus = change is null ? null : GetStatus(change.Removed, template is not null),
        };
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> SaveTemplateAsync(ThemeDesignScope scope, string name, string content, string description, ThemeTemplateFile clonedFrom = null)
    {
        name = name?.Trim();

        if (await _access.GetRefusalAsync(ThemeDesignChange.GetKind(scope)) is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();

        var errors = _checks.CheckTemplate(name, content);

        if (errors.Count > 0)
        {
            return ThemeDesignResult.Failed(errors);
        }

        var live = await _liveItems.GetAsync();

        if (await FindBrokenTemplatesAsync(live, ThemeDesignSnapshot.From(scope, name, content, description)) is { Count: > 0 } broken)
        {
            return ThemeDesignResult.Failed(broken);
        }

        var draft = await LoadOrCreateDraftAsync();
        var change = draft.FindTemplate(scope, name);

        if (change is null)
        {
            if (draft.ChangeCount >= MaxChanges)
            {
                return ThemeDesignResult.Failed(S["A draft can hold up to {0} changes. Publish or discard it first.", MaxChanges]);
            }

            change = new TemplateDraft
            {
                Scope = scope,
                Name = name,
                BaseFingerprint = live.Get(ThemeDesignChange.GetKind(scope), name).Fingerprint,
            };
            draft.Templates.Add(change);
        }

        change.Content = content;
        change.Description = description;
        change.ClonedFrom = clonedFrom ?? change.ClonedFrom;
        change.Removed = false;
        change.ModifiedUtc = _clock.UtcNow;

        await SaveDraftAsync(draft);

        return ThemeDesignResult.Success();
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> RenameTemplateAsync(ThemeDesignScope scope, string name, string newName, string content, string description)
    {
        newName = newName?.Trim() ?? string.Empty;

        if (string.Equals(name, newName, StringComparison.OrdinalIgnoreCase))
        {
            return await SaveTemplateAsync(scope, name, content, description);
        }

        if (await _access.GetRefusalAsync(ThemeDesignChange.GetKind(scope)) is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        var published = await GetPublishedTemplatesAsync(scope);
        var draft = await GetDraftAsync();
        var change = draft?.FindTemplate(scope, name);
        var target = draft?.FindTemplate(scope, newName);
        var isLive = published.Templates.ContainsKey(name ?? string.Empty);

        if (!isLive && change is null)
        {
            return ThemeDesignResult.Failed(S["There is no template named '{0}' to rename.", name]);
        }

        // A name the draft removes is free again, so a rename can be taken back.
        if (target is null ? published.Templates.ContainsKey(newName) : !target.Removed)
        {
            return ThemeDesignResult.Failed(S["There is a template named '{0}' already. Edit that one, or choose another name.", newName]);
        }

        // Both halves must fit, so the template isn't left live under two names.
        var added = (target is null ? 1 : 0) + (isLive && change is null ? 1 : 0);

        if ((draft?.ChangeCount ?? 0) + added > MaxChanges)
        {
            return ThemeDesignResult.Failed(S["A draft can hold up to {0} changes. Publish or discard it first.", MaxChanges]);
        }

        var result = await SaveTemplateAsync(scope, newName, content, description);

        return result.Succeeded
            ? await RemoveTemplateAsync(scope, name)
            : result;
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> RemoveTemplateAsync(ThemeDesignScope scope, string name)
    {
        if (await _access.GetRefusalAsync(ThemeDesignChange.GetKind(scope)) is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        var published = await GetPublishedTemplatesAsync(scope);
        var draft = await LoadOrCreateDraftAsync();
        var change = draft.FindTemplate(scope, name);

        if (!published.Templates.ContainsKey(name ?? string.Empty))
        {
            if (change is null)
            {
                return ThemeDesignResult.Failed(S["There is no template named '{0}' to remove.", name]);
            }

            // The draft added it: removing it just drops it from the draft.
            draft.Templates.Remove(change);
        }
        else
        {
            if (change is null)
            {
                if (draft.ChangeCount >= MaxChanges)
                {
                    return ThemeDesignResult.Failed(S["A draft can hold up to {0} changes. Publish or discard it first.", MaxChanges]);
                }

                change = new TemplateDraft
                {
                    Scope = scope,
                    Name = name,
                    BaseFingerprint = ThemeDesignSnapshot.From(scope, name, published.Templates[name]).Fingerprint,
                };
                draft.Templates.Add(change);
            }

            change.Removed = true;
            change.Content = null;
            change.Description = null;
            change.ClonedFrom = null;
            change.ModifiedUtc = _clock.UtcNow;
        }

        await SaveDraftAsync(draft);

        return ThemeDesignResult.Success();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SiteResourceSummary>> ListResourcesAsync()
    {
        if (!await _access.CanManageAsync(ThemeDesignChangeKind.SiteResource))
        {
            return [];
        }

        var published = await _resourcesDocumentManager.GetOrCreateImmutableAsync();
        var draft = await GetDraftAsync();
        var summaries = new Dictionary<string, SiteResourceSummary>(StringComparer.OrdinalIgnoreCase);

        foreach (var resource in published.Records.Values.Where(resource => !string.IsNullOrEmpty(resource.Name)))
        {
            summaries[resource.Name] = ToSummary(resource, published: true);
        }

        foreach (var change in draft?.Resources ?? [])
        {
            var exists = summaries.TryGetValue(change.Name, out var summary);

            if (!change.Removed && change.Resource is not null)
            {
                summary = ToSummary(change.Resource, exists);
            }

            summary ??= new SiteResourceSummary { Name = change.Name };
            summary.DraftStatus = GetStatus(change.Removed, exists);
            summaries[change.Name] = summary;
        }

        return summaries.Values
            .OrderBy(summary => summary.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <inheritdoc />
    public async Task<SiteResourceDetails> GetResourceAsync(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !await _access.CanManageAsync(ThemeDesignChangeKind.SiteResource))
        {
            return null;
        }

        var published = FindPublishedResource(await _resourcesDocumentManager.GetOrCreateImmutableAsync(), name);
        var change = (await GetDraftAsync())?.FindResource(name);

        if (published is null && change is null)
        {
            return null;
        }

        return new SiteResourceDetails
        {
            Published = published?.Clone(),
            Draft = change is { Removed: false } ? change.Resource?.Clone() : null,
            DraftStatus = change is null ? null : GetStatus(change.Removed, published is not null),
        };
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> SaveResourceAsync(SiteResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);

        if (await _access.GetRefusalAsync(ThemeDesignChangeKind.SiteResource) is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        var candidate = resource.Clone();
        candidate.Name = candidate.Name?.Trim();
        candidate.Themes = (candidate.Themes ?? [])
            .Where(theme => !string.IsNullOrWhiteSpace(theme))
            .Select(theme => theme.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        candidate.Dependencies = (candidate.Dependencies ?? [])
            .Where(dependency => !string.IsNullOrWhiteSpace(dependency))
            .Select(dependency => dependency.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var published = await _resourcesDocumentManager.GetOrCreateImmutableAsync();
        var existing = FindPublishedResource(published, candidate.Name);

        // The draft keeps the published resource's id, so publishing updates it instead of adding another.
        candidate.ItemId = existing?.ItemId ?? candidate.ItemId ?? UniqueId.GenerateId();

        var draft = await LoadOrCreateDraftAsync();

        // Names are unique, and dependencies never loop, across the resources the draft adds or changes and the published
        // ones it leaves alone. The draft's copy of a resource comes first, so its dependencies are the ones followed.
        var others = draft.Resources
            .Where(change => !change.Removed && change.Resource is not null)
            .Select(change => change.Resource)
            .Concat(published.Records.Values.Where(other => draft.FindResource(other.Name) is not { Removed: true }));

        var errors = _resourceValidator.Validate(candidate, others)
            .Select(error => error.ErrorMessage)
            .ToList();

        errors.AddRange(await _checks.CheckAddedResourceRulesAsync(candidate));

        if (errors.Count > 0)
        {
            return ThemeDesignResult.Failed(errors);
        }

        var minifyErrors = _siteResourceService.Prepare(candidate);

        if (minifyErrors.Count > 0)
        {
            return ThemeDesignResult.Failed([S["The {0} has errors and can't be minified. Fix them, or turn minification off for it.", candidate.Type == SiteResourceType.Script ? S["script"] : S["stylesheet"]], .. minifyErrors]);
        }

        var live = await _liveItems.GetAsync();

        // A stylesheet turned into a script, or the other way around, is gone for the templates that ask for it.
        if (await FindBrokenTemplatesAsync(live, ThemeDesignSnapshot.From(candidate)) is { Count: > 0 } broken)
        {
            return ThemeDesignResult.Failed(broken);
        }

        var change = draft.FindResource(candidate.Name);

        if (change is null)
        {
            if (draft.ChangeCount >= MaxChanges)
            {
                return ThemeDesignResult.Failed(S["A draft can hold up to {0} changes. Publish or discard it first.", MaxChanges]);
            }

            change = new SiteResourceDraft { BaseFingerprint = live.Get(ThemeDesignChangeKind.SiteResource, candidate.Name).Fingerprint };
            draft.Resources.Add(change);
        }

        change.Name = candidate.Name;
        change.Resource = candidate;
        change.Removed = false;
        change.ModifiedUtc = _clock.UtcNow;

        await SaveDraftAsync(draft);

        return ThemeDesignResult.Success();
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> RemoveResourceAsync(string name)
    {
        if (await _access.GetRefusalAsync(ThemeDesignChangeKind.SiteResource) is { } refusal)
        {
            return ThemeDesignResult.Failed(refusal);
        }

        if (await FindBrokenTemplatesAsync(await _liveItems.GetAsync(), ThemeDesignSnapshot.Nothing(ThemeDesignChangeKind.SiteResource, name)) is { Count: > 0 } broken)
        {
            return ThemeDesignResult.Failed(broken);
        }

        var published = FindPublishedResource(await _resourcesDocumentManager.GetOrCreateImmutableAsync(), name);
        var draft = await LoadOrCreateDraftAsync();
        var change = draft.FindResource(name);

        if (published is null)
        {
            if (change is null)
            {
                return ThemeDesignResult.Failed(S["There is no site resource named '{0}' to remove.", name]);
            }

            draft.Resources.Remove(change);
        }
        else
        {
            if (change is null)
            {
                if (draft.ChangeCount >= MaxChanges)
                {
                    return ThemeDesignResult.Failed(S["A draft can hold up to {0} changes. Publish or discard it first.", MaxChanges]);
                }

                change = new SiteResourceDraft { BaseFingerprint = ThemeDesignSnapshot.From(published).Fingerprint };
                draft.Resources.Add(change);
            }

            change.Name = published.Name;
            change.Resource = null;
            change.Removed = true;
            change.ModifiedUtc = _clock.UtcNow;
        }

        await SaveDraftAsync(draft);

        return ThemeDesignResult.Success();
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> RevertAsync(ThemeDesignChangeKind kind, string name)
    {
        var draft = await _draftStore.LoadAsync(UserId);
        var template = kind == ThemeDesignChangeKind.SiteResource
            ? null
            : draft?.FindTemplate(kind == ThemeDesignChangeKind.AdminTemplate ? ThemeDesignScope.Admin : ThemeDesignScope.Site, name);
        var resource = kind == ThemeDesignChangeKind.SiteResource ? draft?.FindResource(name) : null;

        if (template is null && resource is null)
        {
            return ThemeDesignResult.Failed(S["Your draft has no change to '{0}'.", name]);
        }

        var live = await _liveItems.GetAsync();

        // Without this change the draft's other templates may ask for something nothing defines, and its preview would fail.
        if (await FindBrokenTemplatesAsync(live, live.Get(kind, name)) is { Count: > 0 } broken)
        {
            return ThemeDesignResult.Failed(broken);
        }

        if (template is not null)
        {
            draft.Templates.Remove(template);
        }
        else
        {
            draft.Resources.Remove(resource);
        }

        draft.ModifiedUtc = _clock.UtcNow;
        await _draftStore.SaveAsync(draft);

        return ThemeDesignResult.Success();
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> DiscardAsync()
    {
        var userId = UserId;

        if (string.IsNullOrEmpty(userId) || await _draftStore.GetAsync(userId) is null)
        {
            return ThemeDesignResult.Failed(S["You have no draft to discard."]);
        }

        await _draftStore.DeleteAsync(userId);

        return ThemeDesignResult.Success();
    }

    /// <inheritdoc />
    public async Task<ThemeDesignResult> SetPreviewAsync(bool preview)
    {
        var draft = await _draftStore.LoadAsync(UserId);

        if (draft is null)
        {
            return ThemeDesignResult.Failed(S["You have no draft to preview."]);
        }

        draft.Preview = preview;
        await _draftStore.SaveAsync(draft);

        return ThemeDesignResult.Success();
    }

    private static ThemeDesignChangeStatus GetStatus(bool removed, bool published)
        => removed ? ThemeDesignChangeStatus.Removed : published ? ThemeDesignChangeStatus.Changed : ThemeDesignChangeStatus.Added;

    private static SiteResource FindPublishedResource(DictionaryDocument<SiteResource> document, string name)
        => string.IsNullOrEmpty(name)
            ? null
            : document.Records.Values.FirstOrDefault(resource => string.Equals(resource.Name, name, StringComparison.OrdinalIgnoreCase));

    private static SiteResourceSummary ToSummary(SiteResource resource, bool published)
        => new()
        {
            Name = resource.Name,
            Description = resource.Description,
            Type = resource.Type,
            Target = resource.Target,
            Placement = resource.Placement,
            Enabled = resource.Enabled,
            Published = published,
            Length = resource.Content?.Length ?? 0,
        };

    private async Task<TemplatesDocument> GetPublishedTemplatesAsync(ThemeDesignScope scope)
        => scope == ThemeDesignScope.Admin
            ? await _adminTemplatesManager.GetOrCreateImmutableAsync()
            : await _templatesManager.GetOrCreateImmutableAsync();

    private async Task<ThemeDesignDraft> LoadOrCreateDraftAsync()
    {
        var userId = UserId;
        var draft = await _draftStore.LoadAsync(userId);

        if (draft is not null)
        {
            return draft;
        }

        var now = _clock.UtcNow;

        return new ThemeDesignDraft
        {
            UserId = userId,
            UserName = _access.UserName,
            CreatedUtc = now,
            ModifiedUtc = now,
        };
    }

    private Task SaveDraftAsync(ThemeDesignDraft draft)
    {
        draft.ModifiedUtc = _clock.UtcNow;

        return _draftStore.SaveAsync(draft);
    }

    // Gets why pages would fail in the preview, and once the whole draft is published, if the draft had this change.
    private async Task<IReadOnlyList<string>> FindBrokenTemplatesAsync(ThemeDesignItemSet live, ThemeDesignSnapshot change)
    {
        var draft = await GetDraftAsync();
        var current = draft is null
            ? live
            : live.With([.. draft.Templates.Select(ThemeDesignSnapshot.From), .. draft.Resources.Select(ThemeDesignSnapshot.From)]);

        return _checks.GetBrokenTemplates(current, [change])
            .Select(_checks.Describe)
            .ToArray();
    }
}
