using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Checks the records a person points a project at, its account and its agreement: a person names only what they may
/// view, in the project's editor and through the API alike. Only a changed value is checked, so a project whose account
/// the person can't view is still theirs to change. That the agreement belongs to the account is a rule of the project
/// itself (<see cref="Agreements.ProjectAgreementHandler"/>).
/// </summary>
internal sealed class ProjectReferenceCheck
{
    private readonly IRecordDirectory _records;
    private readonly IContentManager _contentManager;
    private readonly IAccountContentTypeProvider _accountTypes;

    internal readonly IStringLocalizer S;

    public ProjectReferenceCheck(
        IRecordDirectory records,
        IContentManager contentManager,
        IAccountContentTypeProvider accountTypes,
        IStringLocalizer<ProjectReferenceCheck> stringLocalizer)
    {
        _records = records;
        _contentManager = contentManager;
        _accountTypes = accountTypes;
        S = stringLocalizer;
    }

    /// <summary>
    /// Checks the account a person gives a project.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="current">The project's account now.</param>
    /// <param name="accountId">The account given, or <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why it is refused, or <see langword="null"/>. It never says whether the record exists.</returns>
    public async Task<string> CheckAccountAsync(ClaimsPrincipal user, string current, string accountId, CancellationToken cancellationToken = default)
        => IsUnchanged(current, accountId)
            || (await CanViewAsync(RecordKinds.ContentItem, user, accountId, cancellationToken)
                && await _contentManager.GetAsync(accountId, VersionOptions.Latest) is { } account
                && await _accountTypes.IsAccountTypeAsync(account.ContentType))
                    ? null
                    : S["The account doesn't exist, or you may not view it."].Value;

    /// <summary>
    /// Checks the agreement a person gives a project.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="current">The project's agreement now.</param>
    /// <param name="agreementId">The agreement given, or <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why it is refused, or <see langword="null"/>. It never says whether the record exists.</returns>
    public async Task<string> CheckAgreementAsync(ClaimsPrincipal user, string current, string agreementId, CancellationToken cancellationToken = default)
        => IsUnchanged(current, agreementId) || await CanViewAsync(AgreementsConstants.RecordKind, user, agreementId, cancellationToken)
            ? null
            : S["The agreement doesn't exist, or you may not view it."].Value;

    private static bool IsUnchanged(string current, string given)
        => string.IsNullOrEmpty(given) || string.Equals(current, given, StringComparison.Ordinal);

    // A kind no feature provides, such as agreements while Agreements is off, can't be named at all.
    private async Task<bool> CanViewAsync(string kind, ClaimsPrincipal user, string id, CancellationToken cancellationToken)
        => user is not null
            && _records.GetSource(kind) is { } source
            && await source.CanViewAsync(user, id, cancellationToken);
}
