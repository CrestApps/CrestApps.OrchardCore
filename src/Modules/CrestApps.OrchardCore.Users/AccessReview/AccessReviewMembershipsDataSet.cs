using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// One row per membership that widens what a user sees beyond their roles: the teams, accounts and projects (and what
/// other modules add through <see cref="IAccessReviewSource"/>) they belong to, and their role in each.
/// </summary>
public sealed class AccessReviewMembershipsDataSet : RecordDataSet<AccessReviewMembershipsDataSet.Row>, IAccessReviewDataSet
{
    /// <summary>
    /// The data set's technical name.
    /// </summary>
    public const string DataSetName = "AccessReviewMemberships";

    private readonly ISession _session;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAccessReviewSource[] _sources;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccessReviewMembershipsDataSet"/> class.
    /// </summary>
    public AccessReviewMembershipsDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        IEnumerable<IAccessReviewSource> sources,
        IStringLocalizer<AccessReviewMembershipsDataSet> stringLocalizer)
        : base(new DataSetDescriptor(DataSetName, stringLocalizer["Memberships"], stringLocalizer["One row per team, account, project or other record a user belongs to, with their role in it."])
        {
            References = [AccessReviewSupport.UserReference],
        })
    {
        _session = session;
        _authorizationService = authorizationService;
        _sources = sources.OrderBy(source => source.Name, StringComparer.Ordinal).ToArray();

        var S = stringLocalizer;
        var user = S["User"].Value;
        var membership = S["Membership"].Value;

        var userId = AddField("UserId", S["User ID"], DataFieldType.Text, row => row.Membership.UserId, user);
        userId.IsIdentifier = true;
        userId.References = [AccessReviewSupport.UserReference];
        AddField("UserName", S["User name"], DataFieldType.Text, row => row.UserName, user);
        AddField("Source", S["Source"], DataFieldType.Text, row => row.Source, membership).Description = S["The module that keeps the membership, such as Teams or Projects."].Value;
        AddField("ScopeKind", S["Kind"], DataFieldType.Text, row => row.Membership.ScopeKind, membership);
        AddField("ScopeId", S["Record ID"], DataFieldType.Text, row => row.Membership.ScopeId, membership).IsIdentifier = true;
        AddField("ScopeName", S["Record"], DataFieldType.Text, row => row.Membership.ScopeName, membership);
        AddField("Role", S["Role in it"], DataFieldType.Text, row => row.Membership.Role, membership);
    }

    /// <inheritdoc />
    public override Task<bool> CanReadAsync(DataSourceContext context, CancellationToken cancellationToken = default)
        => AccessReviewSupport.CanReadAsync(_authorizationService, context);

    /// <inheritdoc />
    protected override async IAsyncEnumerable<Row> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (_sources.Length == 0)
        {
            yield break;
        }

        await foreach (var page in AccessReviewSupport.ReadUserPagesAsync(_session, cancellationToken))
        {
            var names = page.ToDictionary(user => user.UserId, user => user.UserName, StringComparer.Ordinal);
            var ids = names.Keys.ToArray();

            foreach (var source in _sources)
            {
                var memberships = await source.ListAsync(ids, cancellationToken) ?? [];

                // A source answers only for the users it was asked about.
                foreach (var membership in memberships
                    .Where(item => item?.UserId is not null && names.ContainsKey(item.UserId))
                    .OrderBy(item => item.UserId, StringComparer.Ordinal)
                    .ThenBy(item => item.ScopeKind, StringComparer.Ordinal)
                    .ThenBy(item => item.ScopeName, StringComparer.OrdinalIgnoreCase))
                {
                    yield return new Row(membership, names[membership.UserId], source.Name);
                }
            }
        }
    }

    /// <summary>
    /// A membership with its user's name and its source.
    /// </summary>
    /// <param name="Membership">The membership.</param>
    /// <param name="UserName">The user's name.</param>
    /// <param name="Source">The source that gave it.</param>
    public sealed record Row(AccessReviewMembership Membership, string UserName, string Source);
}
