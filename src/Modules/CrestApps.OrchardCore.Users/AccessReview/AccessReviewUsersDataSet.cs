using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Users.Models;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// One row per user for the access review: whether they may sign in, with which factors, their roles and what granted
/// them, and when they last signed in. It adds to Orchard Core's Users data set what a reviewer needs to certify access,
/// and never shows a password hash, security stamp, token or recovery code.
/// </summary>
public sealed class AccessReviewUsersDataSet : RecordDataSet<AccessReviewUsersDataSet.Row>, IAccessReviewDataSet
{
    /// <summary>
    /// The data set's technical name.
    /// </summary>
    public const string DataSetName = "AccessReviewUsers";

    private readonly ISession _session;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAccessReviewSignIns _signIns;
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccessReviewUsersDataSet"/> class.
    /// </summary>
    public AccessReviewUsersDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        IAccessReviewSignIns signIns,
        IServiceProvider serviceProvider,
        IStringLocalizer<AccessReviewUsersDataSet> stringLocalizer)
        : base(new DataSetDescriptor(DataSetName, stringLocalizer["Users to review"], stringLocalizer["One row per user: whether they may sign in, their sign-in factors, roles and what granted them, and their last sign-in."])
        {
            References = [AccessReviewSupport.UserReference],
        })
    {
        _session = session;
        _authorizationService = authorizationService;
        _signIns = signIns;
        _serviceProvider = serviceProvider;

        var S = stringLocalizer;
        var user = S["User"].Value;
        var signIn = S["Sign-in"].Value;
        var access = S["Access"].Value;

        var userId = AddField("UserId", S["User ID"], DataFieldType.Text, row => row.User.UserId, user);
        userId.IsIdentifier = true;
        userId.References = [AccessReviewSupport.UserReference];
        AddField("UserName", S["User name"], DataFieldType.Text, row => row.User.UserName, user);
        AddField("Email", S["Email"], DataFieldType.Text, row => row.User.Email, user);
        AddField("EmailConfirmed", S["Email confirmed"], DataFieldType.Boolean, row => row.User.EmailConfirmed, user);
        AddField("Enabled", S["May sign in"], DataFieldType.Boolean, row => row.User.IsEnabled, signIn).Description = S["Off for a disabled user."].Value;
        AddField("TwoFactorEnabled", S["Two-factor sign-in"], DataFieldType.Boolean, row => row.User.TwoFactorEnabled, signIn);
        AddField("Passkeys", S["Passkeys"], DataFieldType.Integer, row => (long)(row.User.Passkeys?.Count ?? 0), signIn);
        AddField("ExternalSignIns", S["External sign-ins"], DataFieldType.Text, row => Join(row.User.LoginInfos?.Select(login => login.LoginProvider)), signIn).Description = S["The identity providers the user signs in with, such as a company directory."].Value;
        AddField("LockedOutUntilUtc", S["Locked out until"], DataFieldType.DateTime, row => row.User.LockoutEndUtc, signIn);
        AddField("FailedSignIns", S["Failed sign-ins"], DataFieldType.Integer, row => (long)row.User.AccessFailedCount, signIn).Description = S["Failed attempts since the last successful sign-in."].Value;
        AddField("LastSignInUtc", S["Last sign-in"], DataFieldType.DateTime, row => row.LastSignInUtc, signIn).Description = S["From the 'Audit trail', while it keeps the sign-in; empty when the 'Audit trail' is off or the user never signed in."].Value;
        AddField("Roles", S["Roles"], DataFieldType.Text, row => Join(row.User.RoleNames), access);
        AddField("RoleCount", S["Number of roles"], DataFieldType.Integer, row => (long)(row.User.RoleNames?.Count ?? 0), access);
        AddField("RoleGrants", S["Roles granted by"], DataFieldType.Text, row => Join(row.Grants.Select(grant => $"{grant.RoleName} ({grant.Source})")), access).Description = S["The roles a membership or subscription gave the user, with what gave them. Other roles were given by hand."].Value;
    }

    /// <inheritdoc />
    public override Task<bool> CanReadAsync(DataSourceContext context, CancellationToken cancellationToken = default)
        => AccessReviewSupport.CanReadAsync(_authorizationService, context);

    /// <inheritdoc />
    protected override async IAsyncEnumerable<Row> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var grants = _serviceProvider.GetService<IRoleGrantService>();

        await foreach (var page in AccessReviewSupport.ReadUserPagesAsync(_session, cancellationToken))
        {
            var signIns = await _signIns.GetLastSignInsAsync([.. page.Select(user => user.UserId)], cancellationToken);

            foreach (var user in page)
            {
                IReadOnlyList<RoleGrant> userGrants = grants is null ? [] : await grants.ListAsync(user.UserId);

                yield return new Row(user, signIns.TryGetValue(user.UserId, out var last) ? last : null, userGrants ?? []);
            }
        }
    }

    private static string Join(IEnumerable<string> values)
        => values?.Where(value => !string.IsNullOrEmpty(value)).ToArray() is { Length: > 0 } list ? string.Join(", ", list) : null;

    /// <summary>
    /// A user with what the review adds to them.
    /// </summary>
    /// <param name="User">The user.</param>
    /// <param name="LastSignInUtc">When they last signed in, in UTC, when known.</param>
    /// <param name="Grants">The roles a source granted them.</param>
    public sealed record Row(User User, DateTime? LastSignInUtc, IReadOnlyList<RoleGrant> Grants);
}
