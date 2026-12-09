using CrestApps.Core.AI;
using CrestApps.OrchardCore.MailingLists.Mailchimp.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.MailingLists.Mailchimp;

/// <summary>
/// Registers the Mailchimp AI tools when the Orchard Core AI Agent feature is on: the connection test, the account's
/// audiences, a list's webhook and a list's merge fields. They run the actions of the settings page and of a list's
/// Mailchimp card through <see cref="Services.MailchimpAdminService"/>. The Mailing Lists Agent names them.
/// </summary>
[Feature(MailchimpConstants.Features.Mailchimp)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MailchimpAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailchimpAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MailchimpAIToolsStartup(IStringLocalizer<MailchimpAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<TestMailchimpConnectionTool>(TestMailchimpConnectionTool.TheName)
            .WithTitle(S["Test Mailchimp Connection"])
            .WithDescription(S["Checks that the saved Mailchimp settings work: whether Mailchimp accepts the API key the settings' secret holds. The key is never shown."])
            .WithCategory(S["Mailing Lists"])
            .Selectable();

        services.AddCoreAITool<ListMailchimpAudiencesTool>(ListMailchimpAudiencesTool.TheName)
            .WithTitle(S["List Mailchimp Audiences"])
            .WithDescription(S["Lists the audiences of the Mailchimp account with their ids, to choose the audience a mailing list is kept in."])
            .WithCategory(S["Mailing Lists"])
            .Selectable();

        services.AddCoreAITool<RegisterMailchimpWebhookTool>(RegisterMailchimpWebhookTool.TheName)
            .WithTitle(S["Register Mailchimp Webhook"])
            .WithDescription(S["Registers the webhook of a mailing list kept in Mailchimp, replacing the one registered before, so Mailchimp tells the site about unsubscribes and bounces at once."])
            .WithCategory(S["Mailing Lists"])
            .AsExternal()
            .Selectable();

        services.AddCoreAITool<CreateMailchimpMergeFieldTool>(CreateMailchimpMergeFieldTool.TheName)
            .WithTitle(S["Create Mailchimp Merge Field"])
            .WithDescription(S["Adds to a mailing list's Mailchimp audience the merge field a member profile field, such as the welcome code, is sent to."])
            .WithCategory(S["Mailing Lists"])
            .AsExternal()
            .Selectable();
    }
}
