using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Expenses.Billing;
using CrestApps.OrchardCore.Projects;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// Expense Billing with Agreements: an agreement's editor says whether its expenses are billed, and at what markup.
/// </summary>
[Feature(ExpensesConstants.Features.Billing)]
[RequireFeatures(AgreementsConstants.Features.Agreements)]
public sealed class AgreementBillingStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDisplayDriver<Agreement, AgreementExpenseTermsDisplayDriver>();
    }
}
