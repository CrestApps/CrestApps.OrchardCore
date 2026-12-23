using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Drivers;

/// <summary>
/// The editor of a request for an authorization: who pays and how, what it allows, and who signs, in their own cards.
/// </summary>
internal sealed class RequestPaymentAuthorizationDisplayDriver : DisplayDriver<RequestPaymentAuthorizationViewModel>
{
    private static readonly LocalizationSource _payerSource = LocalizationSource.Create<RequestPaymentAuthorizationDisplayDriver>("Who pays and how");
    private static readonly LocalizationSource _scopeSource = LocalizationSource.Create<RequestPaymentAuthorizationDisplayDriver>("What it allows");
    private static readonly LocalizationSource _signerSource = LocalizationSource.Create<RequestPaymentAuthorizationDisplayDriver>("Who signs");

    private readonly PaymentAuthorizationDescriptions _descriptions;
    private readonly IRecordDirectory _records;
    private readonly IStringLocalizerFactory _localizerFactory;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public RequestPaymentAuthorizationDisplayDriver(
        PaymentAuthorizationDescriptions descriptions,
        IRecordDirectory records,
        IStringLocalizerFactory localizerFactory,
        IHttpContextAccessor httpContextAccessor)
    {
        _descriptions = descriptions;
        _records = records;
        _localizerFactory = localizerFactory;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> EditAsync(RequestPaymentAuthorizationViewModel model, BuildEditorContext context)
    {
        var kinds = (await _records.GetSearchableSourcesAsync(_httpContextAccessor.HttpContext?.User))
            .Where(source => !string.Equals(source.Kind, PaymentAuthorizationsConstants.RecordKind, StringComparison.Ordinal))
            .Select(source => new SelectListItem(_localizerFactory.Localize(source.DisplayName).Value, source.Kind, string.Equals(source.Kind, model.SourceKind, StringComparison.Ordinal)))
            .OrderBy(option => option.Text, StringComparer.CurrentCulture)
            .ToList();

        return Combine(
            Initialize<RequestPaymentAuthorizationViewModel>("RequestPaymentAuthorizationPayer_Edit", target =>
            {
                Copy(model, target);
                target.RailOptions = [.. _descriptions.GetRails().Select(rail => new SelectListItem(rail.Value, rail.Key))];
            })
                .Location(l => l.Zone("Content", "1").Card(_payerSource, "10")),
            Initialize<RequestPaymentAuthorizationViewModel>("RequestPaymentAuthorizationScope_Edit", target =>
            {
                Copy(model, target);
                target.KindOptions = kinds;
                target.CurrencyOptions = [.. CurrencyCodes.All.Select(currency => new SelectListItem($"{currency.Code} - {currency.EnglishName}", currency.Code))];
            })
                .Location(l => l.Zone("Content", "2").Card(_scopeSource, "20")),
            Initialize<RequestPaymentAuthorizationViewModel>("RequestPaymentAuthorizationSigner_Edit", target => Copy(model, target))
                .Location(l => l.Zone("Content", "3").Card(_signerSource, "30")));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(RequestPaymentAuthorizationViewModel model, UpdateEditorContext context)
    {
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        return await EditAsync(model, context);
    }

    /// <inheritdoc/>
    protected override void BuildPrefix(RequestPaymentAuthorizationViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }

    private static void Copy(RequestPaymentAuthorizationViewModel from, RequestPaymentAuthorizationViewModel to)
    {
        to.Payer = from.Payer;
        to.Rail = from.Rail;
        to.MethodReference = from.MethodReference;
        to.MethodLabel = from.MethodLabel;
        to.Last4 = from.Last4;
        to.HolderType = from.HolderType;
        to.StandardEntryClass = from.StandardEntryClass;
        to.SourceScope = from.SourceScope;
        to.SourceKind = from.SourceKind;
        to.Records = from.Records;
        to.SourceDescription = from.SourceDescription;
        to.MaxAmount = from.MaxAmount;
        to.Currency = from.Currency;
        to.Frequency = from.Frequency;
        to.MaxChargesPerPeriod = from.MaxChargesPerPeriod;
        to.StartDate = from.StartDate;
        to.EndDate = from.EndDate;
        to.SignerName = from.SignerName;
        to.SignerEmail = from.SignerEmail;
        to.Message = from.Message;
        to.SendEmail = from.SendEmail;
    }
}
