using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// Records a saved group of site settings, once every editor of the group has validated it: an invalid post saves
/// nothing and records nothing.
/// </summary>
internal sealed class SiteSettingsAuditTrailDisplayDriver : DisplayDriver<ISite>
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public SiteSettingsAuditTrailDisplayDriver(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public override Task<IDisplayResult> UpdateAsync(ISite model, UpdateEditorContext context)
    {
        var groupId = context.GroupId;
        var modelState = context.Updater.ModelState;
        var user = _httpContextAccessor.HttpContext?.User;
        var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);
        var userName = user?.Identity?.Name;

        // The other editors of the group update after this one, so the post's validity is known only once they all ran.
        ShellScope.AddDeferredTask(scope => RecordIfSavedAsync(scope.ServiceProvider.GetRequiredService<IAuditTrailManager>(), modelState, groupId, userId, userName));

        return Task.FromResult<IDisplayResult>(null);
    }

    internal static Task RecordIfSavedAsync(IAuditTrailManager auditTrailManager, ModelStateDictionary modelState, string groupId, string userId, string userName)
    {
        if (modelState?.IsValid != true || string.IsNullOrEmpty(groupId))
        {
            return Task.CompletedTask;
        }

        return auditTrailManager.RecordEventAsync(new AuditTrailContext<SecurityConfigurationAuditData>(
            SecurityConfigurationAuditTrailEvents.SettingsSaved,
            SecurityConfigurationAuditTrailEvents.CategoryName,
            groupId,
            userId,
            userName,
            new SecurityConfigurationAuditData { Name = groupId }));
    }
}
