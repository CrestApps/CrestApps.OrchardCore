using System.Text.Json;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.ContactCenter.ViewModels;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Omnichannel.Core;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ContactCenter.Drivers;

/// <summary>
/// Adds what only an entry point that answers calls has: a call's queue priority, how long an agent's line rings before
/// voicemail, what happens to a call while closed, the welcome message and phone menu, and where voicemails go.
/// </summary>
internal sealed class ContactCenterEntryPointVoiceDisplayDriver : DisplayDriver<ContactCenterEntryPoint>
{
    private static readonly LocalizationSource _routingSource = LocalizationSource.Create<ContactCenterEntryPointVoiceDisplayDriver>("Routing");
    private static readonly LocalizationSource _hoursSource = LocalizationSource.Create<ContactCenterEntryPointVoiceDisplayDriver>("Hours");
    private static readonly LocalizationSource _welcomeAndIVRMenuSource = LocalizationSource.Create<ContactCenterEntryPointVoiceDisplayDriver>("Welcome and IVR menu");
    private static readonly LocalizationSource _voicemailSource = LocalizationSource.Create<ContactCenterEntryPointVoiceDisplayDriver>("Voicemail");

    private static readonly JsonSerializerOptions _ivrDisplayOptions = new(CatalogDeploymentSerializer.Options)
    {
        WriteIndented = true,
    };

    private readonly ContactCenterAdminFormOptionsProvider _optionsProvider;
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContactCenterEntryPointVoiceDisplayDriver"/> class.
    /// </summary>
    /// <param name="optionsProvider">The admin form options provider.</param>
    /// <param name="siteService">The site service, which holds the approved external destinations.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ContactCenterEntryPointVoiceDisplayDriver(
        ContactCenterAdminFormOptionsProvider optionsProvider,
        ISiteService siteService,
        IStringLocalizer<ContactCenterEntryPointVoiceDisplayDriver> stringLocalizer)
    {
        _optionsProvider = optionsProvider;
        _siteService = siteService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> EditAsync(ContactCenterEntryPoint entryPoint, BuildEditorContext context)
    {
        if (!AnswersCalls(entryPoint))
        {
            return null;
        }

        var viewModel = new EntryPointViewModel
        {
            Id = entryPoint.ItemId,
            TargetType = entryPoint.TargetType,
            TargetAgentId = entryPoint.TargetAgentId,
            Priority = entryPoint.Priority,
            ClosedAction = entryPoint.ClosedAction,
            OverflowQueueId = entryPoint.OverflowQueueId,
            ClosedMessage = entryPoint.ClosedMessage,
            VoicemailEnabled = entryPoint.VoicemailEnabled,
            RingTimeoutSeconds = entryPoint.RingTimeoutSeconds,
            WelcomeMessage = entryPoint.WelcomeMessage,
            VoicemailGreetingText = entryPoint.VoicemailGreetingText,
            VoicemailRecipientAgentId = entryPoint.VoicemailRecipientAgentId,
            VoicemailDestination = entryPoint.VoicemailDestination,
            IvrFlowJson = entryPoint.IvrFlow is null
                ? null
                : JsonSerializer.Serialize(entryPoint.IvrFlow, _ivrDisplayOptions),
        };

        await _optionsProvider.PopulateEntryPointEditorAsync(viewModel);
        viewModel.IvrExternalDestinationOptions = await GetExternalDestinationOptionsAsync();
        viewModel.IvrVoiceMediaOptions = await _optionsProvider.GetVoiceMediaOptionsAsync(selectedMediaId: null);

        // The same agents a line can ring, as a separate list so the two pickers never share a selection.
        viewModel.VoicemailRecipientAgentOptions = viewModel.TargetAgentOptions?
            .Select(option => new SelectListItem(option.Text, option.Value) { Disabled = option.Disabled })
            .ToList() ?? [];

        void Populate(EntryPointViewModel model)
        {
            model.Id = viewModel.Id;
            model.TargetType = viewModel.TargetType;
            model.Priority = viewModel.Priority;
            model.ClosedAction = viewModel.ClosedAction;
            model.OverflowQueueId = viewModel.OverflowQueueId;
            model.OverflowQueueOptions = viewModel.OverflowQueueOptions;
            model.ClosedMessage = viewModel.ClosedMessage;
            model.VoicemailEnabled = viewModel.VoicemailEnabled;
            model.RingTimeoutSeconds = viewModel.RingTimeoutSeconds;
            model.WelcomeMessage = viewModel.WelcomeMessage;
            model.VoicemailGreetingText = viewModel.VoicemailGreetingText;
            model.VoicemailRecipientAgentId = viewModel.VoicemailRecipientAgentId;
            model.VoicemailRecipientAgentOptions = viewModel.VoicemailRecipientAgentOptions;
            model.VoicemailDestination = viewModel.VoicemailDestination;
            model.IvrFlowJson = viewModel.IvrFlowJson;
            model.IvrQueueOptions = viewModel.IvrQueueOptions;
            model.IvrAgentOptions = viewModel.IvrAgentOptions;
            model.IvrExternalDestinationOptions = viewModel.IvrExternalDestinationOptions;
            model.IvrVoiceMediaOptions = viewModel.IvrVoiceMediaOptions;
        }

        return Combine(
            Initialize<EntryPointViewModel>("ContactCenterEntryPointAgentRing_Edit", Populate).Location(l => l.Zone("Content", "2").Card(_routingSource, "2")),
            Initialize<EntryPointViewModel>("ContactCenterEntryPointPriority_Edit", Populate).Location(l => l.Zone("Content", "3").Card(_routingSource, "2")),
            Initialize<EntryPointViewModel>("ContactCenterEntryPointClosedCalls_Edit", Populate).Location(l => l.Zone("Content", "2").Card(_hoursSource, "3")),
            Initialize<EntryPointViewModel>("ContactCenterEntryPointMenu_Edit", Populate).Location(l => l.Zone("Content", "1").Card(_welcomeAndIVRMenuSource, "4")),
            Initialize<EntryPointViewModel>("ContactCenterEntryPointVoicemail_Edit", Populate).Location(l => l.Zone("Content", "1").Card(_voicemailSource, "5")));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ContactCenterEntryPoint entryPoint, UpdateEditorContext context)
    {
        if (!AnswersCalls(entryPoint))
        {
            return null;
        }

        var model = new EntryPointViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // Whether an unanswered specific-agent call goes to voicemail, and the ring window that governs it. The
        // window is always stored as a valid positive value; the checkbox controls whether it is used.
        entryPoint.VoicemailEnabled = model.VoicemailEnabled;
        entryPoint.RingTimeoutSeconds = model.RingTimeoutSeconds;

        entryPoint.Priority = model.Priority;
        entryPoint.ClosedAction = model.ClosedAction;
        entryPoint.OverflowQueueId = string.IsNullOrWhiteSpace(model.OverflowQueueId) ? null : model.OverflowQueueId.Trim();
        entryPoint.ClosedMessage = model.ClosedMessage?.Trim();
        entryPoint.WelcomeMessage = model.WelcomeMessage?.Trim();
        entryPoint.VoicemailGreetingText = string.IsNullOrWhiteSpace(model.VoicemailGreetingText) ? null : model.VoicemailGreetingText.Trim();

        entryPoint.VoicemailDestination = model.VoicemailDestination;
        entryPoint.VoicemailRecipientAgentId = model.VoicemailRecipientAgentId;

        // The ring window is stored within its limits, and only a queue line keeps a mailbox of its own.
        ContactCenterEntryPointEditorRules.ApplyVoice(entryPoint, model.TargetType);

        // The menu tree is edited as JSON. The binder parses it and reports malformed JSON against the field;
        // whether the parsed flow is runnable is checked by the entry point handler, so a recipe import and
        // this editor reject the same flows.
        entryPoint.IvrFlow = model.IvrFlow;

        return await EditAsync(entryPoint, context);
    }

    private static bool AnswersCalls(ContactCenterEntryPoint entryPoint)
        => string.Equals(entryPoint.GetChannel(), OmnichannelConstants.Channels.Phone, StringComparison.OrdinalIgnoreCase);

    // The approved destinations an IVR external transfer may name. A disabled one is still listed, marked, so a
    // menu that names it reads as a choice to revisit rather than an unknown identifier.
    private async Task<IList<SelectListItem>> GetExternalDestinationOptionsAsync()
    {
        var site = await _siteService.GetSiteSettingsAsync();
        var settings = site.GetOrCreate<ContactCenterExternalTransferSettings>();

        return settings.Destinations
            .Where(destination => destination is not null && !string.IsNullOrWhiteSpace(destination.Id))
            .Select(destination => new SelectListItem(DescribeDestination(destination), destination.Id) { Disabled = !destination.Enabled })
            .OrderBy(option => option.Text, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static string DescribeDestination(ContactCenterExternalDestination destination)
    {
        var name = string.IsNullOrWhiteSpace(destination.DisplayName) ? destination.Id : destination.DisplayName;

        return string.IsNullOrWhiteSpace(destination.E164Address)
            ? name
            : $"{name} ({destination.E164Address})";
    }
}
