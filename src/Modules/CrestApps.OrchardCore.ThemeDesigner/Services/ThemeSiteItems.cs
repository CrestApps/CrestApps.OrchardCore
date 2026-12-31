using CrestApps.Core.Services;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using OrchardCore.Documents;
using OrchardCore.Templates.Models;
using OrchardCore.Templates.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Reads what the site has of its own, made outside the profiles: Orchard Core's front-end and admin templates and the
/// site resources, from recipes, other pages or an earlier setup. It shows wherever a profile has nothing by that name.
/// </summary>
internal sealed class ThemeSiteItems
{
    private readonly IDocumentManager<TemplatesDocument> _templatesManager;
    private readonly IDocumentManager<AdminTemplatesDocument> _adminTemplatesManager;
    private readonly IDocumentManager<DictionaryDocument<SiteResource>> _resourcesDocumentManager;
    private readonly INamedCatalogManager<SiteResource> _resourceManager;
    private readonly TemplateOverridesManager _overridesManager;

    public ThemeSiteItems(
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
    /// Gets the site's own items, to read only.
    /// </summary>
    public async Task<ThemeProfileContent> GetAsync(CancellationToken cancellationToken = default)
    {
        var siteTemplates = await _templatesManager.GetOrCreateImmutableAsync();
        var adminTemplates = await _adminTemplatesManager.GetOrCreateImmutableAsync();
        var resources = await _resourcesDocumentManager.GetOrCreateImmutableAsync();

        return new ThemeProfileContent(
        [
            .. siteTemplates.Templates.Select(template => FromTemplate(ThemeProfileItemKinds.SiteTemplate, template.Key, template.Value)),
            .. adminTemplates.Templates.Select(template => FromTemplate(ThemeProfileItemKinds.AdminTemplate, template.Key, template.Value)),
            .. resources.Records.Values.Where(resource => !string.IsNullOrEmpty(resource.Name)).Select(FromResource),
        ]);
    }

    /// <summary>
    /// Deletes one of the site's own items. The caller has checked it.
    /// </summary>
    public async Task RemoveAsync(ThemeProfileItem item, CancellationToken cancellationToken = default)
    {
        if (ThemeProfileItemKinds.IsResource(item.Kind))
        {
            if (await _resourceManager.FindByNameAsync(item.Name, cancellationToken) is { } resource)
            {
                await _resourceManager.DeleteAsync(resource, cancellationToken);
            }

            return;
        }

        if (item.Kind == ThemeProfileItemKinds.AdminTemplate)
        {
            await RemoveTemplateAsync(_adminTemplatesManager, item.Name);
        }
        else
        {
            await RemoveTemplateAsync(_templatesManager, item.Name);
        }

        // Orchard Core remembers which theme or module file a template was cloned from.
        await _overridesManager.ForgetClonesAsync([item.Name], item.Kind == ThemeProfileItemKinds.AdminTemplate);
    }

    private static async Task RemoveTemplateAsync<TDocument>(IDocumentManager<TDocument> documentManager, string name)
        where TDocument : TemplatesDocument, new()
    {
        var document = await documentManager.GetOrCreateMutableAsync();
        document.Templates.Remove(name);
        await documentManager.UpdateAsync(document);
    }

    private static ThemeProfileItem FromTemplate(string kind, string name, Template template)
        => new()
        {
            Kind = kind,
            Name = name,
            Description = template.Description,
            Content = template.Content,
        };

    private static ThemeProfileItem FromResource(SiteResource resource)
        => new()
        {
            Kind = ThemeProfileItemKinds.GetResourceKind(resource.Type),
            Name = resource.Name,
            Description = resource.Description,
            Resource = resource,
            ModifiedUtc = resource.ModifiedUtc ?? resource.CreatedUtc,
            ModifiedBy = resource.Author,
        };
}
