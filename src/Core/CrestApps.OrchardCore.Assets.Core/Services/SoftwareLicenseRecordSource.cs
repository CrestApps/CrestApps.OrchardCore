using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Assets.Core.Services;

/// <summary>
/// Makes software licenses a record kind (<see cref="AssetsConstants.SoftwareLicenseRecordKind"/>), so any module can
/// show a license's product instead of its id, such as the list of follow-ups. Users who may see assets may search them,
/// by product or number.
/// </summary>
public sealed class SoftwareLicenseRecordSource : IRecordSource
{
    private const string EditAction = "Edit";
    private const string LicensesController = "SoftwareLicenses";

    private readonly SoftwareLicenseStore _store;
    private readonly IAuthorizationService _authorizationService;
    private readonly LinkGenerator _linkGenerator;
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseRecordSource"/> class.
    /// </summary>
    /// <param name="store">The software license store.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="linkGenerator">The link generator.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    public SoftwareLicenseRecordSource(
        SoftwareLicenseStore store,
        IAuthorizationService authorizationService,
        LinkGenerator linkGenerator,
        IHttpContextAccessor httpContextAccessor)
    {
        _store = store;
        _authorizationService = authorizationService;
        _linkGenerator = linkGenerator;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc/>
    public string Kind => AssetsConstants.SoftwareLicenseRecordKind;

    /// <inheritdoc/>
    [JsonIgnore]
    public LocalizationSource DisplayName => LocalizationSource.Create<SoftwareLicenseRecordSource>("Software license");

    /// <inheritdoc/>
    public async Task<bool> CanSearchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => user is not null && await _authorizationService.AuthorizeAsync(user, AssetsPermissions.ViewAssets);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RecordSummary>> SearchAsync(RecordSearch search, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(search);

        if (search.Count <= 0 || !await CanSearchAsync(search.User, cancellationToken))
        {
            return [];
        }

        var (_, licenses) = await _store.PageAsync(search.Text, null, 0, search.Count, cancellationToken);

        return [.. licenses.Select(ToSummary)];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, RecordSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
    {
        var wanted = ids?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];

        return wanted.Length == 0
            ? new Dictionary<string, RecordSummary>(StringComparer.Ordinal)
            : (await _store.GetAsync(wanted, cancellationToken)).Select(ToSummary).ToDictionary(summary => summary.Id, StringComparer.Ordinal);
    }

    private RecordSummary ToSummary(SoftwareLicense license)
        => new()
        {
            Id = license.ItemId,
            Title = license.Product,
            Description = license.Number,
            AdminUrl = _httpContextAccessor.HttpContext is { } httpContext
                ? _linkGenerator.GetPathByAction(httpContext, EditAction, LicensesController, new { area = AssetsConstants.Features.Assets, id = license.ItemId })
                : null,
        };
}
