using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Accounts.Agreements;

/// <summary>
/// Lets an agreement's recurring line bill per contact of its account (plan M09 F). It counts the account's members, so
/// it needs the Account Members feature, which registers <see cref="IAccountMemberService"/>.
/// </summary>
[RequireFeatures(AgreementsConstants.Features.Agreements, AccountsConstants.MembersFeature)]
public sealed class AgreementsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.AddAdditionQuantitySource<AccountContactCountSource>();
}

/// <summary>
/// The number of contacts (members) of an agreement's account, read on the billing day.
/// </summary>
internal sealed class AccountContactCountSource : IAdditionQuantitySource
{
    /// <summary>
    /// The source's kind.
    /// </summary>
    public const string SourceKind = "AccountContacts";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<AccountContactCountSource>("Contacts of the account");

    private readonly IAccountMemberService _members;

    public AccountContactCountSource(IAccountMemberService members)
    {
        _members = members;
    }

    public string Kind => SourceKind;

    [System.Text.Json.Serialization.JsonIgnore]
    public LocalizationSource DisplayName => _displayName;

    public async Task<decimal?> GetQuantityAsync(Agreement agreement, DateOnly date, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        return string.IsNullOrEmpty(agreement.AccountId) ? null : (await _members.GetMembersAsync(agreement.AccountId, cancellationToken)).Count;
    }
}
