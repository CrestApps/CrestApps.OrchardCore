using CrestApps.Core.AI;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email;

/// <summary>
/// Registers the AI tools of the business's e-mail addresses and of the e-mail suppression list while the Messaging
/// E-mail and AI features are on: the suppression list, an address's sending health, resuming its bulk sending, testing
/// its servers and changing its settings. Every tool needs Manage channel endpoints, as the addresses and suppression
/// pages do. Suppressing and lifting a suppression ask for approval, because they change who is e-mailed and every
/// mailing list unsubscribes a suppressed address; resuming bulk sending asks too.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
[Feature(MessagingConstants.Feature.Email)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListEmailSuppressionsTool>(ListEmailSuppressionsTool.TheName)
            .WithTitle(S["List E-mail Suppressions"])
            .WithDescription(S["Lists or searches the suppressed e-mail addresses with the reason (bounce, complaint, by hand), the detail, who added it and when. Answers why a customer doesn't get the business's e-mails."])
            .WithCategory(S["Messaging"])
            .Selectable();

        services.AddCoreAITool<SuppressEmailAddressesTool>(SuppressEmailAddressesTool.TheName)
            .WithTitle(S["Suppress E-mail Addresses"])
            .WithDescription(S["Suppresses one or more e-mail addresses by hand, with a note, so no address of the business sends to them. Every mailing list also unsubscribes them, and removing the suppression later does not subscribe them again."])
            .WithCategory(S["Messaging"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<RemoveEmailSuppressionsTool>(RemoveEmailSuppressionsTool.TheName)
            .WithTitle(S["Remove E-mail Suppressions"])
            .WithDescription(S["Takes e-mail addresses off the suppression list so they can be e-mailed again. A contact marked do not e-mail still isn't e-mailed, and mailing lists that unsubscribed them do not subscribe them again."])
            .WithCategory(S["Messaging"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<GetEmailAddressHealthTool>(GetEmailAddressHealthTool.TheName)
            .WithTitle(S["Get E-mail Address Health"])
            .WithDescription(S["Shows an e-mail address's sending health: bounces, complaints and blocks, health level, whether sending is paused, warm-up and today's limit, the last mailbox success or error, and whether it can send bulk mail."])
            .WithCategory(S["Messaging"])
            .Selectable();

        services.AddCoreAITool<ResumeEmailBulkSendingTool>(ResumeEmailBulkSendingTool.TheName)
            .WithTitle(S["Resume E-mail Bulk Sending"])
            .WithDescription(S["Resumes bulk sending from an e-mail address that was paused for poor health; the mail it held back is sent again within its limits."])
            .WithCategory(S["Messaging"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<TestEmailAddressConnectionTool>(TestEmailAddressConnectionTool.TheName)
            .WithTitle(S["Test E-mail Address Connection"])
            .WithDescription(S["Tests an e-mail address's saved SMTP or IMAP connection with its stored password and returns whether the server accepted it, or the error. The password is never shown."])
            .WithCategory(S["Messaging"])
            .Selectable();

        services.AddCoreAITool<SaveEmailAddressSettingsTool>(SaveEmailAddressSettingsTool.TheName)
            .WithTitle(S["Save E-mail Address Settings"])
            .WithDescription(S["Changes an e-mail address's settings: sender name, transport or provider, SMTP and IMAP host, port, security and user, default subject, signature, unsubscribe link, inbound mode and folders, sending limits, warm-up and pausing on poor health. Passwords are never typed here; a change that drops a stored password is refused and made on the address's page."])
            .WithCategory(S["Messaging"])
            .Selectable();
    }
}
