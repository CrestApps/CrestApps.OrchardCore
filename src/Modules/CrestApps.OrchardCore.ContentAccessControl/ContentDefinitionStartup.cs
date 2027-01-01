using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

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
        ServiceDecorators.Decorate<IContentDefinitionManager>(services, (serviceProvider, inner) => new ContentAccessDefinitionManager(
            inner,
            contentType => RequestReindexAsync(serviceProvider, contentType)));
    }

    // The step that keeps the work is asked for with the definition, in one transaction, and the items are indexed right after
    // it. The document of the steps is read and written only just before the commit. The background task saves it every minute
    // while a step is pending, and doing so between the two would fail the save of the type, which can be a long recipe step.
    private static Task RequestReindexAsync(IServiceProvider services, string contentType)
    {
        var steps = services.GetRequiredService<ResumableSteps>();
        var key = RestrictedTypesReindexStep.CreateKey(contentType);

        if (ShellScope.Current is null)
        {
            return RestrictedTypesReindexStep.RequestAsync(steps, key, new RestrictedTypeChange());
        }

        var clock = services.GetRequiredService<IClock>();

        // The scope commits its session in a callback of the same kind, added when the session is made: after this one, then.
        services.GetRequiredService<ISession>();
        ShellScope.RegisterBeforeDispose(_ => RestrictedTypesReindexStep.RequestAsync(steps, key, new RestrictedTypeChange(default, clock.UtcNow)));
        ShellScope.AddDeferredTask(_ => RestrictedTypesReindexStep.IndexNowAsync(contentType, key));

        return Task.CompletedTask;
    }
}
