using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Accounts.ViewModels;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Accounts.Drivers;

/// <summary>
/// The Health card and the child accounts' roll-up in the Overview tab of an account's page. Both are worked out from
/// the data the viewer may see; with no signal present, the health card isn't shown.
/// </summary>
internal sealed class AccountHealthDisplayDriver : ContentDisplayDriver
{
    private readonly IAccountHealthService _health;
    private readonly AccountRollUpService _rollUp;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AccountHealthDisplayDriver(
        IAccountHealthService health,
        AccountRollUpService rollUp,
        IHttpContextAccessor httpContextAccessor)
    {
        _health = health;
        _rollUp = rollUp;
        _httpContextAccessor = httpContextAccessor;
    }

    public override bool CanHandleModel(ContentItem contentItem)
        => contentItem.Has<AccountPart>();

    public override async Task<IDisplayResult> DisplayAsync(ContentItem contentItem, BuildDisplayContext context)
    {
        var httpContext = _httpContextAccessor.HttpContext;

        if (context.DisplayType != OrchardCoreConstants.DisplayType.DetailAdmin || httpContext?.User is not { } user)
        {
            return null;
        }

        var health = await _health.GetHealthAsync(contentItem.ContentItemId, user, httpContext.RequestAborted);
        var children = await _rollUp.GetChildrenAsync(contentItem.ContentItemId, user, httpContext.RequestAborted);
        var results = new List<IDisplayResult>();

        if (health.Score is not null)
        {
            results.Add(Initialize<AccountHealthViewModel>("AccountHealth", model => model.Health = health)
                .Location(OrchardCoreConstants.DisplayType.DetailAdmin, AccountPageTabs.Location(AccountPageTabs.Overview, "3")));
        }

        if (children.Count > 0)
        {
            results.Add(Initialize<AccountRollUpViewModel>("AccountRollUp", model => model.Children = children)
                .Location(OrchardCoreConstants.DisplayType.DetailAdmin, AccountPageTabs.Location(AccountPageTabs.Overview, "4")));
        }

        return results.Count == 0 ? null : Combine(results);
    }
}
