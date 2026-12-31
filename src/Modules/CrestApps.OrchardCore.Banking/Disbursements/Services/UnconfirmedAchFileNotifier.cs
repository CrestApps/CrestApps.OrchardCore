using CrestApps.Core.Support;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Banking.Disbursements.Services;

/// <summary>
/// Tells the person who published a pipeline that a bank file it delivered could not be recorded as sent, or that no step
/// uploaded one it read to a server or sent it to a web API, so they settle it before anyone sends it again or pays its
/// payments another way.
/// </summary>
internal sealed class UnconfirmedAchFileNotifier
{
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public UnconfirmedAchFileNotifier(ILogger<UnconfirmedAchFileNotifier> logger, IStringLocalizer<UnconfirmedAchFileNotifier> stringLocalizer)
    {
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Logs the file now, and sends the notice in a scope of its own once this unit of work is done.
    /// </summary>
    /// <param name="fileId">The file's id.</param>
    /// <param name="fileName">The file's name.</param>
    /// <param name="pipeline">The pipeline that delivered it.</param>
    /// <param name="userId">The user who published the pipeline.</param>
    /// <param name="reason">Why the file could not be recorded as sent, when it is known.</param>
    /// <param name="exception">What failed, when something did.</param>
    public void Report(string fileId, string fileName, string pipeline, string userId, string reason, Exception exception = null)
    {
        _logger.LogError(exception, "The data pipeline '{Pipeline}' delivered the ACH file {FileId}, and the file could not be recorded as sent. {Reason}", pipeline.SanitizeLogValue(), fileId, reason.SanitizeLogValue());

        if (!string.IsNullOrEmpty(userId) && ShellScope.Current is not null)
        {
            DeferredWork.AddEvenWhenUndone("unconfirmed_ach_file", scope => SendAsync(scope.ServiceProvider, S, fileId, fileName, pipeline, userId, reason));
        }
    }

    /// <summary>
    /// Logs a file the pipeline read though none of its steps says that it uploaded it to a server or sent it to a web API,
    /// and sends the notice as <see cref="Report"/> does.
    /// </summary>
    /// <param name="fileId">The file's id.</param>
    /// <param name="fileName">The file's name.</param>
    /// <param name="pipeline">The pipeline that read it.</param>
    /// <param name="userId">The user who published the pipeline.</param>
    public void ReportNotDelivered(string fileId, string fileName, string pipeline, string userId)
    {
        _logger.LogError("The data pipeline '{Pipeline}' read the ACH file {FileId}, and no step says that it uploaded it to a server or sent it to a web API. It is not recorded as sent.", pipeline.SanitizeLogValue(), fileId);

        if (!string.IsNullOrEmpty(userId) && ShellScope.Current is not null)
        {
            DeferredWork.AddEvenWhenUndone("unconfirmed_ach_file", scope => SendAsync(scope.ServiceProvider, S, fileId, fileName, pipeline, userId, null, isDelivered: false));
        }
    }

    internal static async Task SendAsync(IServiceProvider services, IStringLocalizer S, string fileId, string fileName, string pipeline, string userId, string reason, bool isDelivered = true)
    {
        if (services.GetService<INotificationService>() is not { } notifications
            || services.GetService<UserManager<IUser>>() is not { } users
            || await users.FindByIdAsync(userId) is not { } user)
        {
            return;
        }

        await notifications.SendAsync(user, new NotificationMessage
        {
            Subject = S["Check the bank file {0}", fileName ?? fileId],
            Summary = isDelivered
                ? S["The data pipeline {0} delivered the file to the bank, and it could not be recorded as sent. {1}", pipeline, reason ?? string.Empty]
                : S["The data pipeline {0} read the file, and none of its steps uploaded it to a server or sent it to a web API. The file is not recorded as sent. If the bank has it, mark it sent.", pipeline],
            TextBody = S["Check with the bank before anyone sends the file again or pays its payments another way."],
            Url = "~/Admin/banking/ach-files/details/" + fileId,
            Type = AchOriginationConstants.UnconfirmedFileNotificationType,
            ReferenceId = fileId,
        });
    }
}
