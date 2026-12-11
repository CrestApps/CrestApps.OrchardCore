using System.Security.Claims;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Surveys.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Infrastructure.Html;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// The designer's page editor over a draft: the values of a page as the editor shows them, the checks of a posted page,
/// and the change of the page. A bank draws questions into a pool only for a person who may view question banks. The
/// designer and the AI tools edit pages through it.
/// </summary>
public sealed class SurveyDraftPageEditor
{
    private readonly QuestionBankStore _bankStore;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHtmlSanitizerService _htmlSanitizer;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyDraftPageEditor"/> class.
    /// </summary>
    /// <param name="bankStore">The question banks.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="htmlSanitizer">The HTML sanitizer.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public SurveyDraftPageEditor(
        QuestionBankStore bankStore,
        IAuthorizationService authorizationService,
        IHtmlSanitizerService htmlSanitizer,
        IStringLocalizer<SurveyDraftPageEditor> stringLocalizer)
    {
        _bankStore = bankStore;
        _authorizationService = authorizationService;
        _htmlSanitizer = htmlSanitizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Fills the values of a page the editor shows and posts back: title, code, description, visibility, question order,
    /// back button, time limit, branches and pools. The option lists of the editor are left to the caller.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="page">The page.</param>
    /// <returns>The page's editor values.</returns>
    public static SurveyPageEditorViewModel Edit(Survey survey, SurveyPage page)
    {
        ArgumentNullException.ThrowIfNull(page);

        return new SurveyPageEditorViewModel
        {
            SurveyId = survey?.ItemId,
            PageId = page.Id,
            Title = page.Title,
            Name = page.Name,
            Description = page.Description,
            VisibilityMode = page.Visibility?.Mode ?? VisibilityMode.Always,
            VisibilityRule = SurveyRuleJson.Write(page.Visibility?.Rule),
            VisibilityFormula = page.Visibility?.Formula,
            QuestionOrder = page.QuestionOrder,
            AllowBack = page.AllowBack,
            TimeLimitSeconds = page.TimeLimitSeconds,
            Branches = page.Branches.Select(branch => new SurveyBranchEditViewModel
            {
                Id = branch.Id,
                Rule = SurveyRuleJson.Write(branch.Rule),
                Formula = branch.Formula,
                TargetKind = branch.TargetKind,
                TargetId = (branch.TargetKind == BranchTargetKind.Ending ? "ending:" : "page:") + branch.TargetId,
            }).ToList(),
            Pools = page.Pools.Select(pool => new SurveyPoolEditViewModel
            {
                Id = pool.Id,
                Name = pool.Name,
                Title = pool.Title,
                DrawCount = pool.DrawCount,
                Shuffle = pool.Shuffle,
                EvenlyPresent = pool.EvenlyPresent,
                BankId = pool.BankDraws.FirstOrDefault()?.BankId,
                BankTags = string.Join(", ", pool.BankDraws.FirstOrDefault()?.Tags ?? []),
                BankDifficulty = pool.BankDraws.FirstOrDefault()?.Difficulty,
                BankMaxCandidates = pool.BankDraws.FirstOrDefault()?.MaxCandidates,
            }).ToList(),
        };
    }

    /// <summary>
    /// Checks a posted page against the draft it belongs to.
    /// </summary>
    /// <param name="draft">The draft.</param>
    /// <param name="page">The page of the draft the values are for.</param>
    /// <param name="model">The posted values.</param>
    /// <returns>The problems, by field; empty when the page can be changed.</returns>
    public IReadOnlyList<SurveyFieldError> Validate(SurveyDefinition draft, SurveyPage page, SurveyPageEditorViewModel model)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(model);

        var errors = new List<SurveyFieldError>();

        if (!SurveyNames.IsValidVariableCode(model.Name?.Trim()))
        {
            errors.Add(new SurveyFieldError(nameof(model.Name), S["The code needs letters, digits and underscores, and must start with a letter."]));
        }
        else if (draft.Pages.Any(other => other.Id != page.Id && string.Equals(other.Name, model.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add(new SurveyFieldError(nameof(model.Name), S["Another page uses this code."]));
        }

        return errors;
    }

    /// <summary>
    /// Changes a page of a draft to the posted values, which <see cref="Validate"/> accepted. The page is changed in
    /// place; the caller saves the draft.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="model">The posted values.</param>
    /// <param name="user">The person editing, whose right to view question banks decides whether a pool may draw from a bank.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ApplyAsync(SurveyPage page, SurveyPageEditorViewModel model, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(model);

        page.Title = model.Title?.Trim();
        page.Name = model.Name.Trim();
        page.Description = string.IsNullOrWhiteSpace(model.Description) ? null : _htmlSanitizer.Sanitize(model.Description);
        page.Visibility = new SurveyVisibility
        {
            Mode = model.VisibilityMode,
            Rule = model.VisibilityMode == VisibilityMode.Always ? null : SurveyRuleJson.Read(model.VisibilityRule),
            Formula = model.VisibilityMode == VisibilityMode.Always || string.IsNullOrWhiteSpace(model.VisibilityFormula) ? null : model.VisibilityFormula.Trim(),
        };
        page.QuestionOrder = model.QuestionOrder;
        page.AllowBack = model.AllowBack;
        page.TimeLimitSeconds = model.TimeLimitSeconds is > 0 ? model.TimeLimitSeconds : null;
        page.Branches = (model.Branches ?? [])
            .Where(branch => branch is not null && !string.IsNullOrEmpty(branch.TargetId) && branch.TargetId.Contains(':'))
            .Select(branch => new SurveyBranch
            {
                Id = string.IsNullOrEmpty(branch.Id) ? IdGenerator.GenerateId() : branch.Id,
                Rule = SurveyRuleJson.Read(branch.Rule),
                Formula = string.IsNullOrWhiteSpace(branch.Formula) ? null : branch.Formula.Trim(),
                TargetKind = branch.TargetId.StartsWith("ending:", StringComparison.Ordinal) ? BranchTargetKind.Ending : BranchTargetKind.Page,
                TargetId = branch.TargetId.Substring(branch.TargetId.IndexOf(':') + 1),
            })
            .ToList();

        var pools = new List<QuestionPool>();

        // Without ViewQuestionBanks the bank fields are not shown, so the pool keeps the bank draws it already has and the
        // user can't attach a bank. With it, only a bank that exists may be attached.
        var bankIds = user is not null && await _authorizationService.AuthorizeAsync(user, SurveysPermissions.ViewQuestionBanks)
            ? (await _bankStore.GetAllAsync(cancellationToken)).Select(bank => bank.ItemId).ToHashSet(StringComparer.Ordinal)
            : null;

        foreach (var pool in (model.Pools ?? []).Where(pool => pool is not null && !string.IsNullOrWhiteSpace(pool.Title)))
        {
            var existing = page.Pools.FirstOrDefault(item => item.Id == pool.Id);

            if (bankIds is null)
            {
                pools.Add(new QuestionPool
                {
                    Id = string.IsNullOrEmpty(pool.Id) ? IdGenerator.GenerateId() : pool.Id,
                    Name = SurveyNames.IsValidVariableCode(pool.Name?.Trim()) ? pool.Name.Trim() : $"pool_{pools.Count + 1}",
                    Title = pool.Title.Trim(),
                    DrawCount = Math.Max(0, pool.DrawCount),
                    Shuffle = pool.Shuffle,
                    EvenlyPresent = pool.EvenlyPresent,
                    BankDraws = existing?.BankDraws ?? [],
                });

                continue;
            }

            if (!string.IsNullOrEmpty(pool.BankId) && !bankIds.Contains(pool.BankId))
            {
                pool.BankId = null;
            }

            pools.Add(new QuestionPool
            {
                Id = string.IsNullOrEmpty(pool.Id) ? IdGenerator.GenerateId() : pool.Id,
                Name = SurveyNames.IsValidVariableCode(pool.Name?.Trim()) ? pool.Name.Trim() : $"pool_{pools.Count + 1}",
                Title = pool.Title.Trim(),
                DrawCount = Math.Max(0, pool.DrawCount),
                Shuffle = pool.Shuffle,
                EvenlyPresent = pool.EvenlyPresent,
                BankDraws = string.IsNullOrEmpty(pool.BankId)
                    ? []
                    :
                    [
                        new BankDraw
                        {
                            BankId = pool.BankId,
                            Tags = (pool.BankTags ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
                            Difficulty = pool.BankDifficulty is >= 1 and <= 5 ? pool.BankDifficulty : null,
                            MaxCandidates = pool.BankMaxCandidates is > 0 ? Math.Min(pool.BankMaxCandidates.Value, SurveyBankDrawResolver.HardMaxCandidates) : null,
                        },
                        .. (existing?.BankDraws ?? []).Skip(1),
                    ],
            });
        }

        var poolIds = pools.Select(pool => pool.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var question in page.Questions.Where(question => question.PoolId is not null && !poolIds.Contains(question.PoolId)))
        {
            question.PoolId = null;
        }

        page.Pools = pools;
    }
}
