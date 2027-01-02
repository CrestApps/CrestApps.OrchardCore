using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Entities;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// The AI assistant of a desk, on the desk's editor: the chat AI profile and what a triage sets on its own.
/// </summary>
[RequireFeatures(AIFeatureIds.Area)]
internal sealed class TicketDeskAIDisplayDriver : DisplayDriver<TicketDesk>
{
    private static readonly LocalizationSource _aIAssistantSource = LocalizationSource.Create<TicketDeskAIDisplayDriver>("AI assistant");

    private readonly IAIProfileManager _profiles;
    private readonly ISiteService _siteService;
    private readonly IAISuggestionService _suggestions;

    internal readonly IStringLocalizer S;

    // AI Suggestions is resolved on use: it may be off.
    public TicketDeskAIDisplayDriver(
        IAIProfileManager profiles,
        ISiteService siteService,
        IStringLocalizer<TicketDeskAIDisplayDriver> stringLocalizer,
        IAISuggestionService suggestions = null)
    {
        _profiles = profiles;
        _siteService = siteService;
        _suggestions = suggestions;
        S = stringLocalizer;
    }

    private bool SuggestsFiling
        => _suggestions is not null;

    public override IDisplayResult Edit(TicketDesk desk, BuildEditorContext context)
        => Initialize<TicketDeskAIViewModel>("TicketDeskAI_Edit", async model =>
        {
            var settings = desk.TryGet<TicketDeskAISettings>(out var current) ? current : new TicketDeskAISettings();

            var profiles = await _profiles.GetAsync(AIProfileType.Chat);
            var siteProfileId = (await _siteService.GetSiteSettingsAsync()).GetOrCreate<TicketAISettings>().ReplyProfileId;

            model.ProfileId = settings.Disabled ? TicketDeskAIViewModel.Off : settings.ProfileId;
            model.ApplyPriority = settings.ApplyPriority;
            model.SuggestsFiling = SuggestsFiling;
            model.ApplyFiling = settings.AutoApplyConfidence is not null;
            model.ApplyFilingPercent = settings.AutoApplyConfidence is { } confidence ? (int)Math.Round(confidence * 100) : 90;
            model.SiteProfileName = profiles.FirstOrDefault(profile => profile.ItemId == siteProfileId) is { } site ? site.DisplayText ?? site.Name : null;
            model.Profiles = [.. profiles
                .OrderBy(profile => profile.DisplayText ?? profile.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(profile => new SelectListItem(profile.DisplayText ?? profile.Name, profile.ItemId, profile.ItemId == settings.ProfileId && !settings.Disabled))];
        }).Location(l => l.Zone("Content", "7").Card(_aIAssistantSource, "80"));

    public override async Task<IDisplayResult> UpdateAsync(TicketDesk desk, UpdateEditorContext context)
    {
        var model = new TicketDeskAIViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var disabled = string.Equals(model.ProfileId, TicketDeskAIViewModel.Off, StringComparison.Ordinal);
        var profileId = disabled || string.IsNullOrWhiteSpace(model.ProfileId) ? null : model.ProfileId;

        if (profileId is not null && await _profiles.FindByIdAsync(profileId) is null)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.ProfileId), S["Choose an AI profile that exists."]);
        }
        else if (SuggestsFiling && !disabled && model.ApplyFiling && model.ApplyFilingPercent is < 50 or > 100)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.ApplyFilingPercent), S["Choose a confidence from 50 to 100 percent."]);
        }
        else
        {
            // Without AI Suggestions the form doesn't ask for it, so what the desk had stays.
            var confidence = SuggestsFiling
                ? model.ApplyFiling ? Math.Round(model.ApplyFilingPercent / 100m, 2) : (decimal?)null
                : desk.TryGet<TicketDeskAISettings>(out var stored) ? stored.AutoApplyConfidence : null;

            desk.Put(new TicketDeskAISettings
            {
                ProfileId = profileId,
                Disabled = disabled,
                ApplyPriority = !disabled && model.ApplyPriority,
                AutoApplyConfidence = disabled ? null : confidence,
            });
        }

        return Edit(desk, context);
    }
}
