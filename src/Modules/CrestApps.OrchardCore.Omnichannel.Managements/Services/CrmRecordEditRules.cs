using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// The rules of the lead and opportunity editors: a converted lead is a record of what happened before it became a
/// contact, so only someone allowed to correct it may save it, and never its status; a lead takes a status other than
/// the converted one; an opportunity takes a stage of its own type, a probability from 0 to 100, and the new stage's
/// default probability when its stage changes and no other was typed. The part editors and the <c>saveCrmRecord</c>
/// AI tool apply them here.
/// </summary>
internal sealed class CrmRecordEditRules
{
    private readonly INamedCatalog<LeadStatus> _statuses;
    private readonly INamedCatalog<OpportunityStage> _stages;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CrmRecordEditRules"/> class.
    /// </summary>
    /// <param name="statuses">The lead statuses.</param>
    /// <param name="stages">The opportunity stages.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CrmRecordEditRules(
        INamedCatalog<LeadStatus> statuses,
        INamedCatalog<OpportunityStage> stages,
        IAuthorizationService authorizationService,
        IStringLocalizer<CrmRecordEditRules> stringLocalizer)
    {
        _statuses = statuses;
        _stages = stages;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <summary>
    /// Checks whether the user may save a converted lead.
    /// </summary>
    /// <param name="part">The lead part.</param>
    /// <param name="user">The user, or <see langword="null"/>.</param>
    /// <returns>Why the lead can't be saved, or <see langword="null"/> when it is not converted or the user may correct it.</returns>
    public async Task<LocalizedString> CheckConvertedLeadAsync(LeadPart part, ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(part);

        if (!part.IsConverted)
        {
            return null;
        }

        return user is null || !await _authorizationService.AuthorizeAsync(user, OmnichannelConstants.Permissions.EditConvertedLead)
            ? S["This lead was converted, so it can no longer be edited. Edit the contact it became instead."]
            : null;
    }

    /// <summary>
    /// Sets a lead's status when it is one of the statuses a lead can be given by hand.
    /// </summary>
    /// <param name="part">The lead part, not converted.</param>
    /// <param name="statusId">The status, or <see langword="null"/> for none.</param>
    /// <returns>Why the status is refused, or <see langword="null"/> when it was set.</returns>
    public async Task<LocalizedString> SetLeadStatusAsync(LeadPart part, string statusId)
    {
        ArgumentNullException.ThrowIfNull(part);

        var status = string.IsNullOrEmpty(statusId)
            ? null
            : (await _statuses.GetAllAsync()).FirstOrDefault(entry => entry.ItemId == statusId);

        if (!string.IsNullOrEmpty(statusId) && (status is null || status.IsConverted))
        {
            return S["Choose one of the listed statuses. A lead takes the converted status only when it is converted."];
        }

        part.StatusId = statusId;

        return null;
    }

    /// <summary>
    /// Sets an opportunity's stage and probability.
    /// </summary>
    /// <param name="part">The opportunity part.</param>
    /// <param name="type">The opportunity's content type.</param>
    /// <param name="stageId">The stage, or <see langword="null"/> for none.</param>
    /// <param name="probability">The probability that was typed, or <see langword="null"/> when none was.</param>
    /// <param name="probabilityTyped">Whether a probability was typed: when the stage changes and none was, the new
    /// stage's default is taken.</param>
    /// <returns>The refused fields, by the editor's field names; empty when every value was set.</returns>
    public async Task<IReadOnlyList<(string Field, LocalizedString Message)>> SetOpportunityStageAsync(
        OpportunityPart part,
        ContentTypeDefinition type,
        string stageId,
        int? probability,
        bool probabilityTyped)
    {
        ArgumentNullException.ThrowIfNull(part);

        var errors = new List<(string, LocalizedString)>();
        var stages = OpportunityStages.ForType(await _stages.GetAllAsync(), type);
        var stage = stages.FirstOrDefault(entry => entry.ItemId == stageId);

        if (!string.IsNullOrEmpty(stageId) && stage is null)
        {
            errors.Add((nameof(OpportunityPart.StageId), S["Choose one of the stages of this opportunity type."]));
        }

        if (probability is < 0 or > 100)
        {
            errors.Add((nameof(OpportunityPart.Probability), S["The probability must be between 0 and 100."]));
        }

        // A stage change resets the probability to the new stage's default unless the editor typed its own.
        var stageChanged = !string.Equals(part.StageId, stageId, StringComparison.Ordinal);

        part.StageId = string.IsNullOrEmpty(stageId) ? null : stageId;
        part.Probability = stageChanged && !probabilityTyped
            ? stage?.Probability
            : probability;

        return errors;
    }
}
