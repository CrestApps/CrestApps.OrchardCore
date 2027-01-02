using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AccountingSync.Endpoints;

/// <summary>
/// The searches behind the record pickers of the accounting settings and mappings: the records of the chosen accounting
/// package, and the customers of the site. Each answers <c>[{ value, text }]</c>, as the item selector reads.
/// </summary>
internal static class AccountingRecordSearchEndpoints
{
    public const string PackageRouteName = "AccountingSyncPackageRecordSearch";

    public const string CustomerRouteName = "AccountingSyncCustomerSearch";

    private const int Count = 30;

    public static IEndpointRouteBuilder AddAccountingRecordSearchEndpoints(this IEndpointRouteBuilder builder)
    {
        builder.MapGet("Admin/api/crestapps/accounting-sync/package-records/search", SearchPackageAsync)
            .RequireAuthorization()
            .WithName(PackageRouteName);

        builder.MapGet("Admin/api/crestapps/accounting-sync/customers/search", SearchCustomersAsync)
            .RequireAuthorization()
            .WithName(CustomerRouteName);

        return builder;
    }

    internal static async Task<IResult> SearchPackageAsync(
        string kind,
        string query,
        HttpContext httpContext,
        IAuthorizationService authorizationService,
        ISiteService siteService,
        IEnumerable<IAccountingProvider> providers,
        CancellationToken cancellationToken)
    {
        if (!await CanSearchAsync(httpContext, authorizationService))
        {
            return Results.Forbid();
        }

        var settings = await siteService.GetSettingsAsync<AccountingSyncSettings>();

        if (await FindSearchAsync(providers, settings, cancellationToken) is not { } search)
        {
            return Results.Ok(Array.Empty<SearchItem>());
        }

        var records = await search.SearchAsync(kind, query, Count, cancellationToken);

        return Results.Ok(records.Select(record => new SearchItem
        {
            Value = record.Id,
            Text = string.IsNullOrWhiteSpace(record.Name) || record.Name == record.Id ? record.Id : $"{record.Name} ({record.Id})",
        }).ToArray());
    }

    internal static async Task<IResult> SearchCustomersAsync(
        string query,
        HttpContext httpContext,
        IAuthorizationService authorizationService,
        CancellationToken cancellationToken)
    {
        if (!await CanSearchAsync(httpContext, authorizationService))
        {
            return Results.Forbid();
        }

        if (httpContext.RequestServices.GetService<IPartyDirectory>() is not { } parties)
        {
            return Results.Ok(Array.Empty<SearchItem>());
        }

        var items = new List<SearchItem>();

        foreach (var kind in parties.Kinds)
        {
            foreach (var party in await parties.SearchAsync(kind, query, Count, cancellationToken))
            {
                items.Add(new SearchItem { Value = $"{kind}:{party.Id}", Text = $"{party.Name} ({kind})" });
            }
        }

        return Results.Ok(items.OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase).Take(Count).ToArray());
    }

    /// <summary>
    /// The chosen package's search, when the package can be searched and is set up to be reached.
    /// </summary>
    internal static async Task<IAccountingRecordSearch> FindSearchAsync(IEnumerable<IAccountingProvider> providers, AccountingSyncSettings settings, CancellationToken cancellationToken = default)
    {
        if (settings is null || !settings.HasProvider())
        {
            return null;
        }

        var provider = providers.FirstOrDefault(provider => provider.Name == settings.ProviderName);

        return provider is IAccountingRecordSearch search && string.IsNullOrEmpty(await provider.GetNotReadyReasonAsync(cancellationToken))
            ? search
            : null;
    }

    // Managing integrations implies managing the accounting sync, so both the settings and the mappings may search.
    private static Task<bool> CanSearchAsync(HttpContext httpContext, IAuthorizationService authorizationService)
        => authorizationService.AuthorizeAsync(httpContext.User, AccountingSyncPermissions.ManageAccountingSync);

    internal sealed class SearchItem
    {
        public string Value { get; set; }

        public string Text { get; set; }

        public bool IsEnabled { get; set; } = true;
    }
}
