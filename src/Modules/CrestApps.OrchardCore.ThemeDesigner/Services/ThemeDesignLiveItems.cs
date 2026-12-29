using CrestApps.Core.Services;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using OrchardCore.Documents;
using OrchardCore.Templates.Models;
using OrchardCore.Templates.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Reads and changes what is live: Orchard Core's front-end and admin templates and the site resources, whoever added
/// them.
/// </summary>
internal sealed class ThemeDesignLiveItems
{
    private readonly IDocumentManager<TemplatesDocument> _templatesManager;
    private readonly IDocumentManager<AdminTemplatesDocument> _adminTemplatesManager;
    private readonly IDocumentManager<DictionaryDocument<SiteResource>> _resourcesDocumentManager;
    private readonly INamedCatalogManager<SiteResource> _resourceManager;
    private readonly TemplateOverridesManager _overridesManager;

    public ThemeDesignLiveItems(
        IDocumentManager<TemplatesDocument> templatesManager,
        IDocumentManager<AdminTemplatesDocument> adminTemplatesManager,
        IDocumentManager<DictionaryDocument<SiteResource>> resourcesDocumentManager,
        INamedCatalogManager<SiteResource> resourceManager,
        TemplateOverridesManager overridesManager)
    {
        _templatesManager = templatesManager;
        _adminTemplatesManager = adminTemplatesManager;
        _resourcesDocumentManager = resourcesDocumentManager;
        _resourceManager = resourceManager;
        _overridesManager = overridesManager;
    }

    /// <summary>
    /// Gets everything that is live, to read only.
    /// </summary>
    public async Task<ThemeDesignItemSet> GetAsync()
    {
        var siteTemplates = await _templatesManager.GetOrCreateImmutableAsync();
        var adminTemplates = await _adminTemplatesManager.GetOrCreateImmutableAsync();
        var resources = await _resourcesDocumentManager.GetOrCreateImmutableAsync();

        return new ThemeDesignItemSet(
        [
            .. siteTemplates.Templates.Select(template => ThemeDesignSnapshot.From(ThemeDesignScope.Site, template.Key, template.Value)),
            .. adminTemplates.Templates.Select(template => ThemeDesignSnapshot.From(ThemeDesignScope.Admin, template.Key, template.Value)),
            .. resources.Records.Values.Where(resource => !string.IsNullOrEmpty(resource.Name)).Select(ThemeDesignSnapshot.From),
        ]);
    }

    /// <summary>
    /// Makes <paramref name="changes"/> live. The caller has checked them.
    /// </summary>
    public async Task ApplyAsync(IReadOnlyCollection<ThemeDesignSnapshot> changes)
    {
        await ApplyTemplatesAsync(_templatesManager, changes.Where(change => change.Kind == ThemeDesignChangeKind.SiteTemplate).ToArray(), adminTemplates: false);
        await ApplyTemplatesAsync(_adminTemplatesManager, changes.Where(change => change.Kind == ThemeDesignChangeKind.AdminTemplate).ToArray(), adminTemplates: true);

        foreach (var change in changes.Where(change => change.Kind == ThemeDesignChangeKind.SiteResource))
        {
            var existing = await _resourceManager.FindByNameAsync(change.Name);

            if (change.Removed)
            {
                if (existing is not null)
                {
                    await _resourceManager.DeleteAsync(existing);
                }

                continue;
            }

            var target = existing ?? await _resourceManager.NewAsync();

            CopyResource(change.Resource, target);

            if (existing is null)
            {
                await _resourceManager.CreateAsync(target);
            }
            else
            {
                await _resourceManager.UpdateAsync(target);
            }
        }
    }

    private async Task ApplyTemplatesAsync<TDocument>(IDocumentManager<TDocument> documentManager, ThemeDesignSnapshot[] changes, bool adminTemplates)
        where TDocument : TemplatesDocument, new()
    {
        if (changes.Length == 0)
        {
            return;
        }

        var document = await documentManager.GetOrCreateMutableAsync();

        foreach (var change in changes)
        {
            if (change.Removed)
            {
                document.Templates.Remove(change.Name);
            }
            else
            {
                document.Templates[change.Name] = new Template
                {
                    Content = change.Content,
                    Description = change.Description,
                };
            }
        }

        await documentManager.UpdateAsync(document);

        // Orchard Core remembers which theme or module file a template was cloned from, and forgets it when it is deleted.
        var removed = changes.Where(change => change.Removed).Select(change => change.Name).ToArray();

        if (removed.Length > 0)
        {
            await _overridesManager.ForgetClonesAsync(removed, adminTemplates);
        }

        var cloned = changes.Where(change => change.ClonedFrom is not null).ToArray();

        if (cloned.Length > 0)
        {
            var overrides = await _overridesManager.LoadOverridesDocumentAsync(adminTemplates);

            foreach (var change in cloned)
            {
                overrides.Overrides[change.Name] = new TemplateOverride
                {
                    ExtensionId = change.ClonedFrom.ExtensionId,
                    RelativePath = change.ClonedFrom.RelativePath,
                    Hash = change.ClonedFrom.Hash,
                };
            }

            await _overridesManager.UpdateOverridesDocumentAsync(overrides, adminTemplates);
        }
    }

    // Copies what a person controls; the id, the stamps and what is served stay the target's own, and the catalog's
    // handlers work out what is served again.
    private static void CopyResource(SiteResource source, SiteResource target)
    {
        target.Name = source.Name;
        target.Description = source.Description;
        target.Type = source.Type;
        target.Content = source.Content;
        target.Minify = source.Minify;
        target.Target = source.Target;
        target.Themes = [.. source.Themes ?? []];
        target.Placement = source.Placement;
        target.Location = source.Location;
        target.Dependencies = [.. source.Dependencies ?? []];
        target.Position = source.Position;
        target.Enabled = source.Enabled;
    }
}
