using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.ContentAccessControl.Services;

/// <summary>
/// Wraps the content definition manager so that whenever a content type is stored with a different restriction (its
/// <c>Restrict content?</c> setting turned on or off, or a restricting role picker added or removed), the roles of its
/// published items are indexed again once the definition is saved. Every way a type changes goes through here: the type
/// editor, a recipe or deployment's content definition step, and code that alters the type in a migration.
/// </summary>
internal sealed class ContentAccessDefinitionManager : IContentDefinitionManager
{
    private readonly IContentDefinitionManager _inner;
    private readonly Func<string, Task> _reindexAsync;
    private readonly HashSet<string> _scheduled = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentAccessDefinitionManager"/> class.
    /// </summary>
    /// <param name="inner">The content definition manager it wraps.</param>
    /// <param name="reindexAsync">Asks for the indexing of a type's items, to run after the definition is saved.</param>
    public ContentAccessDefinitionManager(
        IContentDefinitionManager inner,
        Func<string, Task> reindexAsync)
    {
        _inner = inner;
        _reindexAsync = reindexAsync;
    }

    public async Task StoreTypeDefinitionAsync(ContentTypeDefinition contentTypeDefinition)
    {
        ArgumentNullException.ThrowIfNull(contentTypeDefinition);

        var before = ContentAccessRestriction.GetRestrictingPartNames(await _inner.LoadTypeDefinitionAsync(contentTypeDefinition.Name));

        await _inner.StoreTypeDefinitionAsync(contentTypeDefinition);

        if (!before.SequenceEqual(ContentAccessRestriction.GetRestrictingPartNames(contentTypeDefinition), StringComparer.Ordinal) &&
            _scheduled.Add(contentTypeDefinition.Name))
        {
            await _reindexAsync(contentTypeDefinition.Name);
        }
    }

    public Task<IEnumerable<ContentTypeDefinition>> LoadTypeDefinitionsAsync()
        => _inner.LoadTypeDefinitionsAsync();

    public Task<IEnumerable<ContentTypeDefinition>> ListTypeDefinitionsAsync()
        => _inner.ListTypeDefinitionsAsync();

    public Task<IEnumerable<ContentPartDefinition>> LoadPartDefinitionsAsync()
        => _inner.LoadPartDefinitionsAsync();

    public Task<IEnumerable<ContentPartDefinition>> ListPartDefinitionsAsync()
        => _inner.ListPartDefinitionsAsync();

    public Task<ContentTypeDefinition> LoadTypeDefinitionAsync(string name)
        => _inner.LoadTypeDefinitionAsync(name);

    public Task<ContentTypeDefinition> GetTypeDefinitionAsync(string name)
        => _inner.GetTypeDefinitionAsync(name);

    public Task<ContentPartDefinition> LoadPartDefinitionAsync(string name)
        => _inner.LoadPartDefinitionAsync(name);

    public Task<ContentPartDefinition> GetPartDefinitionAsync(string name)
        => _inner.GetPartDefinitionAsync(name);

    public Task DeleteTypeDefinitionAsync(string name)
        => _inner.DeleteTypeDefinitionAsync(name);

    public Task DeletePartDefinitionAsync(string name)
        => _inner.DeletePartDefinitionAsync(name);

    public Task StorePartDefinitionAsync(ContentPartDefinition contentPartDefinition)
        => _inner.StorePartDefinitionAsync(contentPartDefinition);

    public Task<string> GetIdentifierAsync()
        => _inner.GetIdentifierAsync();
}
