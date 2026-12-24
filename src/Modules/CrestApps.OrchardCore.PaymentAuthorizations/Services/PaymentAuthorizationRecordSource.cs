using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Makes payment authorizations a record kind, so a signature request can name the one it is for and link to it.
/// </summary>
internal sealed class PaymentAuthorizationRecordSource : IRecordSource
{
    private readonly PaymentAuthorizationStore _store;
    private readonly PaymentAuthorizationDescriptions _descriptions;
    private readonly SiteCalendar _calendar;
    private readonly IAuthorizationService _authorizationService;
    private readonly LinkGenerator _linkGenerator;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public PaymentAuthorizationRecordSource(
        PaymentAuthorizationStore store,
        PaymentAuthorizationDescriptions descriptions,
        SiteCalendar calendar,
        IAuthorizationService authorizationService,
        LinkGenerator linkGenerator,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<PaymentAuthorizationRecordSource> stringLocalizer)
    {
        _store = store;
        _descriptions = descriptions;
        _calendar = calendar;
        _authorizationService = authorizationService;
        _linkGenerator = linkGenerator;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Kind => PaymentAuthorizationsConstants.RecordKind;

    /// <inheritdoc/>
    [JsonIgnore]
    public LocalizationSource DisplayName => LocalizationSource.Create<PaymentAuthorizationRecordSource>("Payment authorization");

    /// <inheritdoc/>
    public async Task<bool> CanSearchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => user is not null && await _authorizationService.AuthorizeAsync(user, PaymentAuthorizationsPermissions.ViewPaymentAuthorizations);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RecordSummary>> SearchAsync(RecordSearch search, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(search);

        if (search.Count <= 0 || !await CanSearchAsync(search.User, cancellationToken))
        {
            return [];
        }

        var (_, items) = await _store.PageAsync(new PaymentAuthorizationFilter { Search = search.Text }, await _calendar.GetTodayAsync(), 0, search.Count, cancellationToken);

        return [.. items.Select(ToSummary)];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, RecordSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
    {
        var wanted = ids?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];

        return wanted.Length == 0
            ? new Dictionary<string, RecordSummary>(StringComparer.Ordinal)
            : (await _store.GetAsync(wanted, cancellationToken)).ToDictionary(authorization => authorization.ItemId, ToSummary, StringComparer.Ordinal);
    }

    private RecordSummary ToSummary(PaymentAuthorization authorization)
        => new()
        {
            Id = authorization.ItemId,
            Title = S["{0}, {1}", authorization.PayerName, _descriptions.GetRail(authorization.Rail)],
            Description = _descriptions.GetCoverage(authorization.Scope),
            AdminUrl = _httpContextAccessor.HttpContext is { } httpContext
                ? _linkGenerator.GetPathByAction(httpContext, "Details", "PaymentAuthorizations", new { area = PaymentAuthorizationsConstants.Features.PaymentAuthorizations, id = authorization.ItemId })
                : null,
        };
}
