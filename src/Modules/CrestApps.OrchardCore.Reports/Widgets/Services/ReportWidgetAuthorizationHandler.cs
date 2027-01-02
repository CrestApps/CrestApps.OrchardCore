using CrestApps.OrchardCore.Reports.Services;
using CrestApps.OrchardCore.Reports.Widgets.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Security;

namespace CrestApps.OrchardCore.Reports.Widgets.Services;

/// <summary>
/// Hides a report widget on the admin dashboard from a person who may not run its report or isn't in its audience, and
/// shows it to one who may (WP15-T02). The dashboard shows a person who doesn't manage it the widgets they may view
/// (<see cref="CommonPermissions.ViewContent"/> on the widget), so this decides that check for report widgets: the
/// report's own permission, not the content permission, says who sees the tile.
/// </summary>
internal sealed class ReportWidgetAuthorizationHandler : AuthorizationHandler<PermissionRequirement, ContentItem>
{
    private readonly IServiceProvider _serviceProvider;

    public ReportWidgetAuthorizationHandler(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement, ContentItem resource)
    {
        if (requirement.Permission.Name != CommonPermissions.ViewContent.Name)
        {
            return;
        }

        bool visible;

        if (resource.TryGet<ReportWidgetPart>(out var part))
        {
            visible = await CanViewAsync(part, resource, context);
        }
        else if (resource.TryGet<ReportDesignWidgetPart>(out var designPart)
            && _serviceProvider.GetService<ReportDesignWidgetService>() is { } designs)
        {
            visible = await designs.CanViewAsync(designPart, context.User);
        }
        else
        {
            return;
        }

        if (visible)
        {
            context.Succeed(requirement);
        }
        else
        {
            context.Fail();
        }
    }

    private async Task<bool> CanViewAsync(ReportWidgetPart part, ContentItem widget, AuthorizationHandlerContext context)
    {
        if (context.User is null || !ReportWidgetAudience.Includes(context.User, part.Roles))
        {
            return false;
        }

        var reportName = part.ReportName;
        var typeDefinition = await _serviceProvider.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(widget.ContentType);
        var settings = typeDefinition?.Parts
            .FirstOrDefault(typePart => typePart.PartDefinition.Name == nameof(ReportWidgetPart))?
            .GetSettings<ReportWidgetPartSettings>();

        if (!string.IsNullOrEmpty(settings?.ReportName))
        {
            reportName = settings.ReportName;
        }

        var descriptor = string.IsNullOrEmpty(reportName) ? null : _serviceProvider.GetRequiredService<IReportManager>().GetDescriptor(reportName);

        return descriptor is not null
            && await _serviceProvider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(context.User, descriptor.Permission);
    }
}
