using System.Globalization;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// Saves every version of every account that has an account team again, a batch at a time, so the account team index
/// (the "my accounts" scope of plan 16.2) gets the rows of the accounts saved before it existed. It picks up where it
/// stopped on its next run, and saving a version again is safe to repeat.
/// </summary>
public sealed class AccountTeamReindexStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "Accounts.TeamReindex";

    private const int AccountsPerRun = 200;
    private const string CursorKey = "after";

    private readonly ISession _session;
    private readonly IContentDefinitionManager _contentDefinitionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountTeamReindexStep"/> class.
    /// </summary>
    public AccountTeamReindexStep(ISession session, IContentDefinitionManager contentDefinitionManager)
    {
        _session = session;
        _contentDefinitionManager = contentDefinitionManager;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var contentTypes = (await _contentDefinitionManager.ListTypeDefinitionsAsync())
            .Where(type => type.Parts.Any(part => string.Equals(part.PartDefinition.Name, AccountsConstants.ContentParts.Team, StringComparison.Ordinal)))
            .Select(type => type.Name)
            .ToArray();

        if (contentTypes.Length == 0)
        {
            return true;
        }

        var afterId = context.Data.TryGetValue(CursorKey, out var cursor) && long.TryParse(cursor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
        var batch = await _session.Query<ContentItem, ContentItemIndex>(index =>
                (index.Published || index.Latest) && index.ContentType.IsIn(contentTypes) && index.DocumentId > afterId)
            .OrderBy(index => index.DocumentId)
            .Take(AccountsPerRun)
            .ListAsync(cancellationToken);
        var items = batch.ToList();

        foreach (var contentItem in items.Where(item => item.Has<AccountTeamPart>()))
        {
            await _session.SaveAsync(contentItem, cancellationToken: cancellationToken);
        }

        if (items.Count < AccountsPerRun)
        {
            return true;
        }

        context.Data[CursorKey] = items.Max(item => item.Id).ToString(CultureInfo.InvariantCulture);

        return false;
    }
}
