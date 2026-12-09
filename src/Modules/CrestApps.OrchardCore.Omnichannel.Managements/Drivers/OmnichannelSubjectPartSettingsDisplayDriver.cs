using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentTypes.Editors;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Drivers;

internal sealed class OmnichannelSubjectPartSettingsDisplayDriver : ContentTypePartDefinitionDisplayDriver<OmnichannelSubjectPart>
{
    private readonly ICatalog<OmnichannelCampaign> _campaignCatalog;
    private readonly ICatalog<OmnichannelChannelEndpoint> _channelEndpointsCatalog;
    private readonly ActivityChannelOptions _activityChannelOptions;
    private readonly SubjectFlowSettingsRules _rules;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OmnichannelSubjectPartSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="campaignCatalog">The campaign catalog.</param>
    /// <param name="channelEndpointsCatalog">The channel endpoints catalog.</param>
    /// <param name="activityChannelOptions">The channels activities can be created on.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OmnichannelSubjectPartSettingsDisplayDriver(
        ICatalog<OmnichannelCampaign> campaignCatalog,
        ICatalog<OmnichannelChannelEndpoint> channelEndpointsCatalog,
        IOptions<ActivityChannelOptions> activityChannelOptions,
        SubjectFlowSettingsRules rules,
        IStringLocalizer<OmnichannelSubjectPartSettingsDisplayDriver> stringLocalizer)
    {
        _campaignCatalog = campaignCatalog;
        _channelEndpointsCatalog = channelEndpointsCatalog;
        _activityChannelOptions = activityChannelOptions.Value;
        _rules = rules;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(ContentTypePartDefinition contentTypePartDefinition, BuildEditorContext context)
    {
        return Initialize<OmnichannelSubjectPartSettingsViewModel>("OmnichannelSubjectPartSettings_Edit", async model =>
        {
            var settings = contentTypePartDefinition.GetSettings<OmnichannelSubjectPartSettings>();

            model.Direction = settings.Direction;
            model.InteractionType = settings.InteractionType;
            model.Channel = settings.Channel;
            model.ChannelEndpointId = settings.ChannelEndpointId;
            model.DefaultCampaignId = settings.DefaultCampaignId;
            model.RequireDisposition = settings.RequireDisposition;

            model.Directions =
            [
                new(S["Outbound"], nameof(SubjectDirection.Outbound)),
                new(S["Inbound"], nameof(SubjectDirection.Inbound)),
            ];

            model.InteractionTypes =
            [
                new(S["Manual"], nameof(ActivityInteractionType.Manual)),
                new(S["Automated"], nameof(ActivityInteractionType.Automated)),
            ];

            // The channels the enabled features create activities on: Phone and SMS always, and each channel feature's
            // own (Email, for one) when it is enabled.
            model.Channels = _activityChannelOptions.Channels.Values
                .Select(channel => new SelectListItem(channel.DisplayName.Value, channel.Channel))
                .ToList();

            model.ChannelEndpoints = (await _channelEndpointsCatalog.GetAllAsync())
                .Where(endpoint => _activityChannelOptions.Channels.Keys.Any(endpoint.HasCapability))
                .Select(endpoint => new SelectListItem($"{endpoint.DisplayText} ({endpoint.Value})", endpoint.ItemId))
                .OrderBy(item => item.Text);

            model.Campaigns = (await _campaignCatalog.GetAllAsync())
                .Select(campaign => new SelectListItem(campaign.DisplayText, campaign.ItemId))
                .OrderBy(item => item.Text);
        }).Location(l => l.Zone("Content", "1").Card(S["Settings"], "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(ContentTypePartDefinition contentTypePartDefinition, UpdateTypePartEditorContext context)
    {
        var model = new OmnichannelSubjectPartSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var (settings, errors) = _rules.Build(
            model.Direction,
            model.InteractionType,
            model.Channel,
            model.ChannelEndpointId,
            model.DefaultCampaignId,
            model.RequireDisposition);

        foreach (var (field, message) in errors)
        {
            context.Updater.ModelState.AddModelError($"{Prefix}.{field}", message);
        }

        context.Builder.WithSettings(settings);

        return Edit(contentTypePartDefinition, context);
    }
}
