using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

internal sealed class RmmConnectionHandler : AuditedCatalogEntryHandlerBase<RmmConnection>
{
    internal readonly IStringLocalizer S;

    public RmmConnectionHandler(IHttpContextAccessor httpContextAccessor, IClock clock, IStringLocalizer<RmmConnectionHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        S = stringLocalizer;
    }

    public override Task ValidatingAsync(ValidatingContext<RmmConnection> context, CancellationToken cancellationToken = default)
    {
        var connection = context.Model;

        connection.Name = connection.Name?.Trim();

        if (string.IsNullOrEmpty(connection.Name))
        {
            context.Result.Fail(new ValidationResult(S["Name the connection."], [nameof(RmmConnection.Name)]));
        }

        if (string.IsNullOrEmpty(connection.Provider))
        {
            context.Result.Fail(new ValidationResult(S["Choose the RMM tool."], [nameof(RmmConnection.Provider)]));
        }

        if (string.IsNullOrEmpty(connection.DataConnectionId))
        {
            context.Result.Fail(new ValidationResult(S["Choose the data connection with the tool's address and credentials."], [nameof(RmmConnection.DataConnectionId)]));
        }

        if (string.IsNullOrEmpty(connection.TriageDeskId))
        {
            context.Result.Fail(new ValidationResult(S["Choose the desk of alerts nobody mapped to an account."], [nameof(RmmConnection.TriageDeskId)]));
        }

        return Task.CompletedTask;
    }
}

internal sealed class RmmAccountMappingHandler : AuditedCatalogEntryHandlerBase<RmmAccountMapping>
{
    private readonly RmmAccountMappingStore _store;

    internal readonly IStringLocalizer S;

    public RmmAccountMappingHandler(RmmAccountMappingStore store, IHttpContextAccessor httpContextAccessor, IClock clock, IStringLocalizer<RmmAccountMappingHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        _store = store;
        S = stringLocalizer;
    }

    public override async Task ValidatingAsync(ValidatingContext<RmmAccountMapping> context, CancellationToken cancellationToken = default)
    {
        var mapping = context.Model;

        mapping.ExternalOrganizationId = mapping.ExternalOrganizationId?.Trim();

        if (string.IsNullOrEmpty(mapping.ConnectionId))
        {
            context.Result.Fail(new ValidationResult(S["Choose the connection."], [nameof(RmmAccountMapping.ConnectionId)]));
        }

        if (string.IsNullOrEmpty(mapping.ExternalOrganizationId))
        {
            context.Result.Fail(new ValidationResult(S["Choose the organization in the RMM tool."], [nameof(RmmAccountMapping.ExternalOrganizationId)]));
        }

        if (string.IsNullOrEmpty(mapping.AccountId))
        {
            context.Result.Fail(new ValidationResult(S["Choose the account."], [nameof(RmmAccountMapping.AccountId)]));
        }

        // One mapping per organization of a connection.
        if (await _store.FindAsync(mapping.ConnectionId, mapping.ExternalOrganizationId, cancellationToken) is { } existing && existing.ItemId != mapping.ItemId)
        {
            context.Result.Fail(new ValidationResult(S["The organization is already mapped."], [nameof(RmmAccountMapping.ExternalOrganizationId)]));
        }
    }
}
