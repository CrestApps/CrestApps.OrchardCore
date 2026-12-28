using CrestApps.OrchardCore.ContentAccessControl.Migrations;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Indexes the roles of a content type's items again when its restriction changes, however the type is changed (the
/// type editor, a recipe, a deployment or code). It wraps the content definition manager, so it runs after the other
/// startups.
/// </summary>
public sealed class ContentDefinitionStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ServiceDecorators.Order;

    public override void ConfigureServices(IServiceCollection services)
    {
        // Deferred, so it runs once the scope that changed the type has saved the definition.
        ServiceDecorators.Decorate<IContentDefinitionManager>(services, (_, inner) => new ContentAccessDefinitionManager(
            inner,
            contentType => ShellScope.AddDeferredTask(scope => ContentAccessControlMigrations.IndexItemsAsync(scope.ServiceProvider, [contentType]))));
    }
}
