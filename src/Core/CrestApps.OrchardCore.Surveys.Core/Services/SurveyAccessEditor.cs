using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// The access and settings page of a survey: its editor (the <see cref="SurveysConstants.AccessEditorGroupId"/> group of
/// the survey's display drivers) and the save, which clears the site-wide numbers of the test responses of a survey that
/// becomes anonymous and records the change in the audit trail. The page and the AI tools save access through it.
/// </summary>
public sealed class SurveyAccessEditor
{
    private readonly IDisplayManager<Survey> _displayManager;
    private readonly ISurveyManager _manager;
    private readonly SurveyResponseStore _responses;
    private readonly ISurveyAuditTrail _auditTrail;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyAccessEditor"/> class.
    /// </summary>
    /// <param name="displayManager">The survey editor.</param>
    /// <param name="manager">The survey manager.</param>
    /// <param name="responses">The responses.</param>
    /// <param name="auditTrail">The audit trail.</param>
    public SurveyAccessEditor(
        IDisplayManager<Survey> displayManager,
        ISurveyManager manager,
        SurveyResponseStore responses,
        ISurveyAuditTrail auditTrail)
    {
        _displayManager = displayManager;
        _manager = manager;
        _responses = responses;
        _auditTrail = auditTrail;
    }

    /// <summary>
    /// Builds the access and settings editor of a survey.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="updater">The model updater.</param>
    /// <returns>The editor.</returns>
    public Task<IShape> BuildEditorAsync(Survey survey, IUpdateModel updater)
        => _displayManager.BuildEditorAsync(survey, updater, false, SurveysConstants.AccessEditorGroupId);

    /// <summary>
    /// Updates a survey from its access and settings editor and, when every editor accepted the values, saves it. The
    /// survey is changed in place either way, as on the page.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="updater">The model updater; its model state holds the editors' errors.</param>
    /// <param name="actorId">The person who saves.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The editor, and whether the survey was saved.</returns>
    public async Task<(IShape Editor, bool Saved)> UpdateAsync(Survey survey, IUpdateModel updater, string actorId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);
        ArgumentNullException.ThrowIfNull(updater);

        var wasAnonymous = SurveyAnonymity.IsAnonymous(survey);
        var editor = await _displayManager.UpdateEditorAsync(survey, updater, false, SurveysConstants.AccessEditorGroupId);

        if (!updater.ModelState.IsValid)
        {
            return (editor, false);
        }

        // A survey that becomes anonymous has only test responses (the editor refuses the change otherwise), and they lose
        // their site-wide numbers, which an anonymous survey never shows next to a named response's number. Only once
        // every editor has validated, so a refused save changes no response.
        if (!wasAnonymous && SurveyAnonymity.IsAnonymous(survey))
        {
            await SurveyAnonymousNumbers.ClearAsync(_responses, survey.ItemId, cancellationToken);
        }

        await _manager.UpdateAsync(survey, null, cancellationToken);
        await _auditTrail.RecordAsync(SurveyAuditEvents.AccessChanged, new SurveyAuditEntry
        {
            ActorId = actorId,
            SurveyId = survey.ItemId,
            SurveyName = survey.Name,
        }, cancellationToken);

        return (editor, true);
    }
}
