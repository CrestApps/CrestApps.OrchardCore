using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Payroll.Handlers;

/// <summary>
/// When an income tax rule for a past pay date is added or changed, opens the check of the pay it applies to and tells
/// who saved it.
/// </summary>
internal sealed class IncomeTaxRuleChangeObserver : IIncomeTaxRuleObserver
{
    private readonly IMissingTaxService _missingTaxes;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly INotifier _notifier;
    private bool _told;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxRuleChangeObserver"/> class.
    /// </summary>
    /// <param name="missingTaxes">Opens the checks of pay that went out.</param>
    /// <param name="httpContextAccessor">Says whether a person saved the rule.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public IncomeTaxRuleChangeObserver(IMissingTaxService missingTaxes, IHttpContextAccessor httpContextAccessor, INotifier notifier, IHtmlLocalizer<IncomeTaxRuleChangeObserver> htmlLocalizer)
    {
        _missingTaxes = missingTaxes;
        _httpContextAccessor = httpContextAccessor;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <inheritdoc />
    public async Task SavedAsync(IncomeTaxRule rule, bool added, CancellationToken cancellationToken = default)
    {
        var opened = await _missingTaxes.OpenReviewsAsync(rule, added, cancellationToken);

        // A recipe saves many rules at once: say it once.
        if (opened.Count > 0 && !_told && _httpContextAccessor.HttpContext?.User?.Identity?.IsAuthenticated == true)
        {
            _told = true;
            await _notifier.WarningAsync(H["This changes the taxes of pay that went out already. Check it under 'Payroll' > 'Liabilities and filings' > 'Missing taxes'."]);
        }
    }
}
