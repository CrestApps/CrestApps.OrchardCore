using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Agreements.Drivers;

/// <summary>
/// The Recurring Lines card of the agreement editor, for people who may see agreement money: what is billed each period,
/// its quantity (fixed or read from a source on the billing day), price, cost and pro-rata policy.
/// </summary>
internal sealed class AgreementAdditionsDisplayDriver : DisplayDriver<Agreement>
{
    private readonly IEnumerable<IAdditionQuantitySource> _sources;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IStringLocalizer S;

    public AgreementAdditionsDisplayDriver(
        IEnumerable<IAdditionQuantitySource> sources,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<AgreementAdditionsDisplayDriver> stringLocalizer)
    {
        _sources = sources;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _localizerFactory = localizerFactory;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(Agreement agreement, BuildEditorContext context)
    {
        if (!await CanSeeMoneyAsync())
        {
            return null;
        }

        return Initialize<AgreementAdditionsViewModel>("AgreementAdditions_Edit", model =>
        {
            model.Currency = agreement.Currency;
            model.Rows = [.. (agreement.Additions ?? []).Select(ToRow), new AdditionRowViewModel { IsNew = true }];
            model.Sources = [.. _sources.Select(source => new SelectListItem(_localizerFactory.Localize(source.DisplayName).Value, source.Kind))];
        }).Location(l => l.Zone("Content", "4").Card(S["Recurring Lines"], "40"));
    }

    public override async Task<IDisplayResult> UpdateAsync(Agreement agreement, UpdateEditorContext context)
    {
        if (!await CanSeeMoneyAsync())
        {
            return null;
        }

        var model = new AgreementAdditionsViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var existing = (agreement.Additions ?? []).Where(addition => !string.IsNullOrEmpty(addition.Id)).ToDictionary(addition => addition.Id, StringComparer.Ordinal);
        agreement.Additions = [.. (model.Rows ?? [])
            .Where(row => !row.Remove && !(row.IsNew && string.IsNullOrWhiteSpace(row.Description)))
            .Select(row =>
            {
                var addition = !string.IsNullOrEmpty(row.Id) && existing.TryGetValue(row.Id, out var found) ? found : new AgreementAddition { Id = Guid.NewGuid().ToString("n")[..12] };
                addition.Description = row.Description?.Trim();
                addition.ProductId = string.IsNullOrWhiteSpace(row.ProductId) ? null : row.ProductId.Trim();
                addition.Quantity = row.Quantity;
                addition.QuantitySource = string.IsNullOrWhiteSpace(row.QuantitySource) ? null : row.QuantitySource;
                addition.UnitPrice = row.UnitPrice;
                addition.UnitCost = row.UnitCost;
                addition.Frequency = row.Frequency;
                addition.Timing = row.Timing;
                addition.ProRata = row.ProRata;
                addition.Start = row.Start;
                addition.End = row.End;

                return addition;
            })];

        return await EditAsync(agreement, context);
    }

    private static AdditionRowViewModel ToRow(AgreementAddition addition)
        => new()
        {
            Id = addition.Id,
            Description = addition.Description,
            ProductId = addition.ProductId,
            Quantity = addition.Quantity,
            QuantitySource = addition.QuantitySource,
            UnitPrice = addition.UnitPrice,
            UnitCost = addition.UnitCost,
            Frequency = addition.Frequency,
            Timing = addition.Timing,
            ProRata = addition.ProRata,
            Start = addition.Start,
            End = addition.End,
        };

    private async Task<bool> CanSeeMoneyAsync()
        => _httpContextAccessor.HttpContext?.User is { } user && await _authorizationService.AuthorizeAsync(user, AgreementsPermissions.ViewAgreementFinancials);
}
