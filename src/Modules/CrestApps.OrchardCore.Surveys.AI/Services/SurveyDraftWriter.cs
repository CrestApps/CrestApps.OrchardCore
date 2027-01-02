using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Surveys.AI.Services;

/// <summary>
/// Saves what a model wrote into a survey's draft. The model can take minutes, so the survey is read again before it is
/// saved, and it is saved only when nobody changed the draft in the meantime.
/// <para>
/// Every read and write has a scope of its own: a chat turn runs all its tool calls in one scope, whose session neither
/// saves a new survey before the turn ends nor reads again a survey it has read, so the next call would not see what this
/// one saved.
/// </para>
/// </summary>
internal static class SurveyDraftWriter
{
    /// <summary>
    /// Creates a survey that later calls of the same chat turn find.
    /// </summary>
    /// <param name="surveys">The survey manager of the current scope.</param>
    /// <param name="request">The survey.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The survey.</returns>
    public static Task<Survey> CreateAsync(ISurveyManager surveys, SurveyCreateRequest request, CancellationToken cancellationToken)
        => InOwnScopeAsync(surveys, manager => manager.CreateSurveyAsync(request, cancellationToken));

    /// <summary>
    /// Reads a survey as it is stored now, with what earlier calls of the same chat turn saved.
    /// </summary>
    /// <param name="surveys">The survey manager of the current scope.</param>
    /// <param name="surveyId">The survey.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The survey, or <see langword="null"/>.</returns>
    public static Task<Survey> ReadAsync(ISurveyManager surveys, string surveyId, CancellationToken cancellationToken)
        => InOwnScopeAsync(surveys, async manager => await manager.FindByIdAsync(surveyId, cancellationToken));

    /// <summary>
    /// Reads the survey again (in a child scope inside a shell, so the read sees what other requests saved while the model
    /// ran rather than this scope's copy), changes a copy of its current draft and saves it with the stamp of the draft the
    /// model worked from: a co-author's edit, a publish or an access change made meanwhile is never overwritten.
    /// </summary>
    /// <param name="surveys">The survey manager of the current scope.</param>
    /// <param name="surveyId">The survey.</param>
    /// <param name="stamp">When the draft the model worked from was saved, or <see langword="null"/> when it never was.</param>
    /// <param name="change">Changes the draft and answers whether there is anything to save.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see cref="SurveyErrorCode.None"/>, or why nothing was saved.</returns>
    public static Task<SurveyErrorCode> SaveAsync(ISurveyManager surveys, string surveyId, DateTime? stamp, Func<SurveyDefinition, bool> change, CancellationToken cancellationToken)
        => InOwnScopeAsync(surveys, manager => SaveCoreAsync(manager, surveyId, stamp, change, cancellationToken));

    private static async Task<TResult> InOwnScopeAsync<TResult>(ISurveyManager surveys, Func<ISurveyManager, Task<TResult>> action)
    {
        if (ShellScope.Current is null)
        {
            return await action(surveys);
        }

        var result = default(TResult);

        // What the scope saved is committed when it ends, before the answer goes back.
        await ShellScope.UsingChildScopeAsync(async scope => result = await action(scope.ServiceProvider.GetRequiredService<ISurveyManager>()));

        return result;
    }

    private static async Task<SurveyErrorCode> SaveCoreAsync(ISurveyManager surveys, string surveyId, DateTime? stamp, Func<SurveyDefinition, bool> change, CancellationToken cancellationToken)
    {
        var current = await surveys.FindByIdAsync(surveyId, cancellationToken);

        if (current is null)
        {
            return SurveyErrorCode.NotFound;
        }

        // A draft never saved has no stamp, and the manager has nothing to compare it with.
        if (stamp is null && current.DraftModifiedUtc is not null)
        {
            return SurveyErrorCode.Busy;
        }

        var draft = SurveyDefinitionCloner.Clone(current.Draft) ?? new SurveyDefinition();

        return change(draft)
            ? await surveys.SaveDraftAsync(current, draft, stamp, cancellationToken)
            : SurveyErrorCode.None;
    }
}
