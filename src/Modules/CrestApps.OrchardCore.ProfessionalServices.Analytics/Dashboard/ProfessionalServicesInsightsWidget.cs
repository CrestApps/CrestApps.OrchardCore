using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Security;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Dashboard;

/// <summary>
/// The professional services insights on the admin dashboard: the most severe open cards the viewer may see, and a link to all of them.
/// </summary>
public sealed class ProfessionalServicesInsightsWidgetPart : ContentPart
{
    /// <summary>
    /// The content type of the widget.
    /// </summary>
    public const string WidgetType = "ProfessionalServicesInsightsWidget";

    /// <summary>
    /// Gets or sets how many cards the widget shows, 1 to 20.
    /// </summary>
    public int MaxCards { get; set; } = 5;
}

/// <summary>
/// Shows the widget's cards, read from the stored insights and checked against the viewer's scope.
/// </summary>
internal sealed class ProfessionalServicesInsightsWidgetPartDisplayDriver : ContentPartDisplayDriver<ProfessionalServicesInsightsWidgetPart>
{
    private readonly ProfessionalServicesInsightService _insights;
    private readonly ProfessionalServicesInsightAccess _access;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public ProfessionalServicesInsightsWidgetPartDisplayDriver(
        ProfessionalServicesInsightService insights,
        ProfessionalServicesInsightAccess access,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<ProfessionalServicesInsightsWidgetPartDisplayDriver> stringLocalizer)
    {
        _insights = insights;
        _access = access;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override IDisplayResult Display(ProfessionalServicesInsightsWidgetPart part, BuildPartDisplayContext context)
        => Initialize<ProfessionalServicesInsightsWidgetViewModel>(GetDisplayShapeType(context), async model =>
        {
            var httpContext = _httpContextAccessor.HttpContext;
            var user = httpContext?.User;

            model.CanView = await _access.CanViewAsync(user);

            if (!model.CanView)
            {
                return;
            }

            var visible = await _access.FilterAsync(user, await _insights.GetLatestAsync(ProfessionalServicesInsightStatus.Open, null, httpContext.RequestAborted), httpContext.RequestAborted);

            model.Open = visible.Count;
            model.Insights = [.. visible.Take(Math.Clamp(part.MaxCards, 1, 20))];
        }).Location("DetailAdmin", "Content:5").Location("Detail", "Content:5");

    public override IDisplayResult Edit(ProfessionalServicesInsightsWidgetPart part, BuildPartEditorContext context)
        => Initialize<ProfessionalServicesInsightsWidgetEditViewModel>(GetEditorShapeType(context), model => model.MaxCards = part.MaxCards);

    public override async Task<IDisplayResult> UpdateAsync(ProfessionalServicesInsightsWidgetPart part, UpdatePartEditorContext context)
    {
        var model = new ProfessionalServicesInsightsWidgetEditViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.MaxCards is < 1 or > 20)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MaxCards), S["Show between 1 and 20 cards."]);
        }

        part.MaxCards = Math.Clamp(model.MaxCards, 1, 20);

        return await EditAsync(part, context);
    }
}

/// <summary>
/// Shows the insights widget on the admin dashboard only to people with
/// <see cref="ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics"/>: the dashboard shows a person who doesn't manage it the widgets
/// they may view (<see cref="CommonPermissions.ViewContent"/> on the widget), so this decides that check for the widget.
/// </summary>
internal sealed class ProfessionalServicesInsightsWidgetAuthorizationHandler : AuthorizationHandler<PermissionRequirement, ContentItem>
{
    private readonly IServiceProvider _serviceProvider;

    public ProfessionalServicesInsightsWidgetAuthorizationHandler(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement, ContentItem resource)
    {
        if (requirement.Permission.Name != CommonPermissions.ViewContent.Name || !resource.Has<ProfessionalServicesInsightsWidgetPart>())
        {
            return;
        }

        // Resolved on use: the authorization service would otherwise depend on itself.
        if (context.User is not null && await _serviceProvider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(context.User, ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics))
        {
            context.Succeed(requirement);
        }
        else
        {
            context.Fail();
        }
    }
}
