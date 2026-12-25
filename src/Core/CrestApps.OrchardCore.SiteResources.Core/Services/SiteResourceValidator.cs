using System.ComponentModel.DataAnnotations;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.SiteResources.Models;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Documents;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.SiteResources.Services;

/// <summary>
/// The rules every site resource follows, whether it is saved from the admin, a recipe or another module.
/// </summary>
public sealed class SiteResourceValidator
{
    /// <summary>
    /// The largest content a site resource may hold, in characters.
    /// </summary>
    public const int MaxContentLength = 1024 * 1024;

    private readonly IDocumentManager<DictionaryDocument<SiteResource>> _documentManager;
    private readonly ResourceManagementOptions _resourceOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteResourceValidator"/> class.
    /// </summary>
    /// <param name="documentManager">The document the site resources catalog is stored in.</param>
    /// <param name="resourceOptions">The resources the modules and themes define.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteResourceValidator(
        IDocumentManager<DictionaryDocument<SiteResource>> documentManager,
        IOptions<ResourceManagementOptions> resourceOptions,
        IStringLocalizer<SiteResourceValidator> stringLocalizer)
    {
        _documentManager = documentManager;
        _resourceOptions = resourceOptions.Value;
        S = stringLocalizer;
    }

    /// <summary>
    /// Validates <paramref name="resource"/> against the published site resources.
    /// </summary>
    /// <param name="resource">The resource to validate.</param>
    public async Task<IReadOnlyList<ValidationResult>> ValidateAsync(SiteResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);

        var document = await _documentManager.GetOrCreateImmutableAsync();

        return Validate(resource, document.Records.Values);
    }

    /// <summary>
    /// Validates <paramref name="resource"/> against the names and dependencies of the other resources.
    /// </summary>
    /// <param name="resource">The resource to validate.</param>
    /// <param name="stored">Every stored site resource. The stored copy of <paramref name="resource"/> is left out.</param>
    public IReadOnlyList<ValidationResult> Validate(SiteResource resource, IEnumerable<SiteResource> stored)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(stored);

        var others = stored.Where(other => other is not null && other.ItemId != resource.ItemId).ToList();
        var errors = new List<ValidationResult>();

        if (string.IsNullOrWhiteSpace(resource.Name))
        {
            errors.Add(new ValidationResult(S["Name is required."], [nameof(SiteResource.Name)]));
        }
        else if (!SiteResourceNames.IsValid(resource.Name))
        {
            errors.Add(new ValidationResult(S["Use up to {0} letters, digits, dots, dashes and underscores for the name, starting with a letter or a digit.", SiteResourceNames.MaxLength], [nameof(SiteResource.Name)]));
        }
        else if (others.Exists(other => string.Equals(other.Name, resource.Name, StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add(new ValidationResult(S["Another site resource is already named '{0}'.", resource.Name], [nameof(SiteResource.Name)]));
        }
        else if (IsDefinedByModuleOrTheme(resource))
        {
            errors.Add(new ValidationResult(S["A module or theme already defines a {0} named '{1}'. Choose another name.", resource.GetResourceType(), resource.Name], [nameof(SiteResource.Name)]));
        }

        if (string.IsNullOrWhiteSpace(resource.Content))
        {
            errors.Add(new ValidationResult(S["Enter the stylesheet or the script."], [nameof(SiteResource.Content)]));
        }
        else if (resource.Content.Length > MaxContentLength)
        {
            errors.Add(new ValidationResult(S["A site resource can hold up to {0:N0} characters.", MaxContentLength], [nameof(SiteResource.Content)]));
        }

        if (resource.Dependencies?.Any(dependency => IsNamed(dependency, resource.Name)) == true)
        {
            errors.Add(new ValidationResult(S["A site resource can't depend on itself."], [nameof(SiteResource.Dependencies)]));
        }
        else if (FindDependencyLeadingBack(resource, others) is { } dependency)
        {
            errors.Add(new ValidationResult(S["This resource can't depend on '{0}', because '{0}' depends on it, directly or through other site resources.", dependency], [nameof(SiteResource.Dependencies)]));
        }

        return errors;
    }

    // The first dependency that leads back to the resource through the other site resources of its type. The resource
    // manager refuses such a loop, so every page that loads one of its resources would fail, and the page to edit them too
    // when one is on every admin page.
    private static string FindDependencyLeadingBack(SiteResource resource, List<SiteResource> others)
    {
        if (string.IsNullOrWhiteSpace(resource.Name) || resource.Dependencies is not { Count: > 0 })
        {
            return null;
        }

        var byName = new Dictionary<string, SiteResource>(StringComparer.OrdinalIgnoreCase);

        foreach (var other in others.Where(other => other.Type == resource.Type && !string.IsNullOrWhiteSpace(other.Name)))
        {
            byName.TryAdd(other.Name.Trim(), other);
        }

        foreach (var dependency in resource.Dependencies)
        {
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<string>([dependency]);

            while (pending.TryPop(out var name))
            {
                if (!visited.Add(NameOf(name)) || !byName.TryGetValue(NameOf(name), out var other))
                {
                    continue;
                }

                foreach (var next in other.Dependencies ?? [])
                {
                    if (IsNamed(next, resource.Name))
                    {
                        return NameOf(dependency);
                    }

                    pending.Push(next);
                }
            }
        }

        return null;
    }

    private static bool IsNamed(string dependency, string name)
        => string.Equals(NameOf(dependency), name?.Trim(), StringComparison.OrdinalIgnoreCase);

    // A dependency names a resource, and may ask for a version of it after a colon.
    private static string NameOf(string dependency)
        => (dependency ?? string.Empty).Split(':')[0].Trim();

    private bool IsDefinedByModuleOrTheme(SiteResource resource)
    {
        var resourceType = resource.GetResourceType();

        return _resourceOptions.ResourceManifests.Any(manifest =>
            manifest.GetResources(resourceType).Keys.Any(name => string.Equals(name, resource.Name, StringComparison.OrdinalIgnoreCase)));
    }
}
