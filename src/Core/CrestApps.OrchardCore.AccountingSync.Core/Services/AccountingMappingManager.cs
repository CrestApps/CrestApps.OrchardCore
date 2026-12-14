using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Core.Handlers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// Manages the accounting mappings.
/// </summary>
public sealed class AccountingMappingManager : CatalogManager<AccountingMapping>, IAccountingMappingManager
{
    private readonly AccountingMappingStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingMappingManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public AccountingMappingManager(
        AccountingMappingStore store,
        IEnumerable<ICatalogEntryHandler<AccountingMapping>> handlers,
        ILogger<CatalogManager<AccountingMapping>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
    }

    /// <inheritdoc/>
    public Task<AccountingMapping> FindAsync(string providerName, string kind, string localId, CancellationToken cancellationToken = default)
        => _store.FindAsync(providerName, kind, localId?.Trim(), cancellationToken);
}

/// <summary>
/// Stamps mappings, trims them, and refuses a mapping without a provider, kind or ids, or of a record of the site the
/// provider maps already. The editor, the sync and recipes go through it alike.
/// </summary>
internal sealed class AccountingMappingHandler : AuditedCatalogEntryHandlerBase<AccountingMapping>
{
    private static readonly string[] _kinds =
    [
        AccountingSyncConstants.MappingKinds.Customer,
        AccountingSyncConstants.MappingKinds.Item,
        AccountingSyncConstants.MappingKinds.TaxCode,
    ];

    private readonly AccountingMappingStore _store;

    internal readonly IStringLocalizer S;

    public AccountingMappingHandler(
        AccountingMappingStore store,
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        IStringLocalizer<AccountingMappingHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        _store = store;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task InitializedAsync(InitializedContext<AccountingMapping> context, CancellationToken cancellationToken = default)
    {
        await base.InitializedAsync(context, cancellationToken);
        Normalize(context.Model);
    }

    /// <inheritdoc/>
    public override async Task UpdatingAsync(UpdatingContext<AccountingMapping> context, CancellationToken cancellationToken = default)
    {
        await base.UpdatingAsync(context, cancellationToken);
        Normalize(context.Model);
    }

    /// <inheritdoc/>
    public override async Task ValidatingAsync(ValidatingContext<AccountingMapping> context, CancellationToken cancellationToken = default)
    {
        var mapping = context.Model;

        Normalize(mapping);

        if (string.IsNullOrEmpty(mapping.ProviderName))
        {
            context.Result.Fail(new ValidationResult(S["Choose the accounting package."], [nameof(AccountingMapping.ProviderName)]));
        }

        if (!_kinds.Contains(mapping.Kind, StringComparer.Ordinal))
        {
            context.Result.Fail(new ValidationResult(S["Choose what is mapped: a customer, an item or a tax code."], [nameof(AccountingMapping.Kind)]));
        }

        if (string.IsNullOrEmpty(mapping.LocalId))
        {
            context.Result.Fail(new ValidationResult(S["Enter the record of this site."], [nameof(AccountingMapping.LocalId)]));
        }

        if (string.IsNullOrEmpty(mapping.ExternalId))
        {
            context.Result.Fail(new ValidationResult(S["Enter the id of the record in the accounting package."], [nameof(AccountingMapping.ExternalId)]));
        }

        if (context.Result.Succeeded && await _store.IsTakenAsync(mapping, cancellationToken))
        {
            context.Result.Fail(new ValidationResult(S["This record of the site is mapped already. Edit its mapping instead."], [nameof(AccountingMapping.LocalId)]));
        }
    }

    private static void Normalize(AccountingMapping mapping)
    {
        mapping.ProviderName = Clean(mapping.ProviderName);
        mapping.Kind = Clean(mapping.Kind);
        mapping.LocalId = Clean(mapping.LocalId);
        mapping.LocalName = Clean(mapping.LocalName);
        mapping.ExternalId = Clean(mapping.ExternalId);
        mapping.ExternalName = Clean(mapping.ExternalName);
    }

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
