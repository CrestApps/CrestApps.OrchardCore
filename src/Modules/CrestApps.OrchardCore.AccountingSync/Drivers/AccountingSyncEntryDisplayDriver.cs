using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.AccountingSync.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AccountingSync.Drivers;

/// <summary>
/// Builds the rows of the sync log. Times are shown in the site's time zone, and amounts only to people who may see the
/// accounting amounts.
/// </summary>
internal sealed class AccountingSyncEntryDisplayDriver : DisplayDriver<AccountingSyncEntry>
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<IAccountingProvider> _providers;
    private readonly ILocalClock _localClock;

    public AccountingSyncEntryDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IEnumerable<IAccountingProvider> providers,
        ILocalClock localClock)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _providers = providers;
        _localClock = localClock;
    }

    public override Task<IDisplayResult> DisplayAsync(AccountingSyncEntry entry, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        return CombineAsync(
            Row("AccountingSyncEntry_Fields_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            Row("AccountingSyncEntry_Description_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            Row("AccountingSyncEntry_Tags_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            Row("AccountingSyncEntry_Meta_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "When:5"),
            Row("AccountingSyncEntry_Buttons_SummaryAdmin", entry).Location("Actions:5"));
    }

    private ShapeResult Row(string shapeType, AccountingSyncEntry entry)
        => Initialize<AccountingSyncEntryRowViewModel>(shapeType, async model =>
        {
            var user = _httpContextAccessor.HttpContext?.User;

            model.Entry = entry;
            model.ShowAmount = await _authorizationService.AuthorizeAsync(user, AccountingSyncPermissions.ViewAccountingFinancials);
            model.CanManage = await _authorizationService.AuthorizeAsync(user, AccountingSyncPermissions.ManageAccountingSync);
            model.ProviderDisplayName = _providers.FirstOrDefault(provider => provider.Name == entry.ProviderName)?.DisplayName ?? entry.ProviderName;
            model.Created = await ToLocalAsync(entry.CreatedUtc);
            model.Completed = entry.CompletedUtc is { } completed ? await ToLocalAsync(completed) : null;
            model.NextAttempt = entry.Status == WorkQueues.LeasedWorkItemStatus.Pending ? await ToLocalAsync(entry.NextAttemptUtc) : null;
        });

    private async Task<DateTimeOffset?> ToLocalAsync(DateTime utc)
        => utc == default ? null : await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)));
}
