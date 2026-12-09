using System.Security.Claims;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// The base of the AI tools of question banks: the banks pages check one site-wide permission (View question banks to
/// read, Manage question banks to change), and a bank is found by its id or technical name.
/// </summary>
public abstract class QuestionBankToolBase : SurveysAIToolBase
{
    /// <summary>
    /// Finds a bank by its id or technical name after checking a permission of the banks pages.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="user">The user.</param>
    /// <param name="reference">The bank's id or technical name.</param>
    /// <param name="permission">The permission the page checks.</param>
    /// <param name="refused">How a refusal starts, such as "Nothing was listed".</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bank, or the sentence that says why the tool can't go on.</returns>
    protected static async Task<(QuestionBank Bank, string Error)> AuthorizeBankAsync(
        IServiceProvider services,
        ClaimsPrincipal user,
        string reference,
        Permission permission,
        string refused,
        CancellationToken cancellationToken)
    {
        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, permission))
        {
            return (null, $"{refused}: the user isn't allowed to {(permission.Name == SurveysPermissions.ViewQuestionBanks.Name ? "view" : "manage")} question banks.");
        }

        if (string.IsNullOrWhiteSpace(reference))
        {
            return (null, $"{refused}: say which question bank, by its technical name or id (find it with listRecords and the kind {SurveysAIConstants.RecordKinds.QuestionBank}).");
        }

        var bank = await FindBankAsync(services, reference, cancellationToken);

        return bank is null
            ? (null, $"{refused}: there is no question bank '{reference.Trim()}'. Find it with listRecords and the kind {SurveysAIConstants.RecordKinds.QuestionBank}.")
            : (bank, null);
    }

    /// <summary>
    /// Finds a bank by its id or technical name.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="reference">The bank's id or technical name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bank, or <see langword="null"/>.</returns>
    protected static async Task<QuestionBank> FindBankAsync(IServiceProvider services, string reference, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        var banks = services.GetRequiredService<QuestionBankStore>();

        return await banks.FindByIdAsync(reference.Trim(), cancellationToken)
            ?? await banks.FindByNameAsync(reference.Trim(), cancellationToken);
    }

    /// <summary>
    /// Describes a bank question for the model.
    /// </summary>
    /// <param name="question">The question.</param>
    /// <param name="modified">The local time it was last changed.</param>
    /// <returns>The fields.</returns>
    protected static object Describe(BankQuestion question, string modified)
        => new
        {
            id = question.ItemId,
            name = question.Question?.Name,
            title = question.Question?.Title,
            type = question.Question?.ControlType,
            tags = question.Tags ?? [],
            difficulty = question.Difficulty,
            retired = question.Retired,
            revision = question.Revision,
            modified,
        };
}
