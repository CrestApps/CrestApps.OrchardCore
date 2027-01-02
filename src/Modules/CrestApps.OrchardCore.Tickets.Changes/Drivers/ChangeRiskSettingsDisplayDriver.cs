using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tickets.Changes.Drivers;

/// <summary>
/// The Change Risk card of <b>Settings &gt; Service Desk</b>: the questions of the risk questionnaire, the points an
/// answer adds, and the scores from which a change is of medium, high or critical risk. A weight whose rule is more than
/// one answer (set by a recipe) is kept as it is.
/// </summary>
internal sealed class ChangeRiskSettingsDisplayDriver : SiteDisplayDriver<ChangeRiskSettings>
{
    private static readonly LocalizationSource _changeRiskSource = LocalizationSource.Create<ChangeRiskSettingsDisplayDriver>("Change risk");

    /// <summary>
    /// The settings group of Settings &gt; Service Desk.
    /// </summary>
    public const string GroupId = "service-desk";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public ChangeRiskSettingsDisplayDriver(IHttpContextAccessor httpContextAccessor, IAuthorizationService authorizationService, IStringLocalizer<ChangeRiskSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => GroupId;

    public override IDisplayResult Edit(ISite site, ChangeRiskSettings settings, BuildEditorContext context)
        => Initialize<ChangeRiskSettingsViewModel>("ChangeRiskSettings_Edit", model =>
        {
            var effective = settings?.Questions is { Count: > 0 } ? settings : ChangeRiskSettings.CreateDefault();

            model.MediumFrom = effective.MediumFrom;
            model.HighFrom = effective.HighFrom;
            model.CriticalFrom = effective.CriticalFrom;
            model.Questions = [.. effective.Questions.Select(question => new ChangeRiskQuestionRow { Key = question.Key, Text = question.Text, Choices = string.Join(", ", question.Choices) })];
            model.Weights = [.. effective.Weights.Where(IsSimple).Select(weight => new ChangeRiskWeightRow { Question = weight.Rule.Conditions[0].Source, Answer = weight.Rule.Conditions[0].Values[0], Points = weight.Points })];
            model.KeptWeights = effective.Weights.Count(weight => !IsSimple(weight));
        }).Location(l => l.Zone("Content", "6").Card(_changeRiskSource, "70"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TicketsPermissions.ManageTicketSettings))
        .OnGroup(SettingsGroupId);

    public override async Task<IDisplayResult> UpdateAsync(ISite site, ChangeRiskSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TicketsPermissions.ManageTicketSettings))
        {
            return null;
        }

        var model = new ChangeRiskSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var kept = (settings?.Questions is { Count: > 0 } ? settings : ChangeRiskSettings.CreateDefault()).Weights.Where(weight => !IsSimple(weight)).ToList();

        settings.Questions = [.. (model.Questions ?? [])
            .Where(row => !string.IsNullOrWhiteSpace(row.Key) && !string.IsNullOrWhiteSpace(row.Text))
            .Select(row => new ChangeRiskQuestion
            {
                Key = row.Key.Trim(),
                Text = row.Text.Trim(),
                Choices = [.. (row.Choices ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal)],
            })
            .DistinctBy(question => question.Key, StringComparer.OrdinalIgnoreCase)];
        settings.Weights = [.. kept, .. (model.Weights ?? [])
            .Where(row => !string.IsNullOrWhiteSpace(row.Question) && !string.IsNullOrWhiteSpace(row.Answer) && row.Points != 0)
            .Select(row => ChangeRiskWeight.When(row.Question.Trim(), row.Answer.Trim(), row.Points))];
        settings.MediumFrom = model.MediumFrom;
        settings.HighFrom = model.HighFrom;
        settings.CriticalFrom = model.CriticalFrom;

        if (!(settings.MediumFrom <= settings.HighFrom && settings.HighFrom <= settings.CriticalFrom))
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.HighFrom), S["The scores must go up from medium to high to critical."]);
        }

        if (settings.Questions.Count == 0)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.Questions), S["Keep at least one question; without any, the default questionnaire is used."]);
        }

        return Edit(site, settings, context);
    }

    private static bool IsSimple(ChangeRiskWeight weight)
        => weight?.Rule is { Groups.Count: 0, Conditions.Count: 1 } rule
            && rule.Conditions[0] is { Operator: ConditionOperator.Is, Values.Count: 1 } condition
            && !string.IsNullOrEmpty(condition.Source);
}
