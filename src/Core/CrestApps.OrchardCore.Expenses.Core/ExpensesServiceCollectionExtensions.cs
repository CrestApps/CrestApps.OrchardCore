using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Numbering;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using OrchardCore.Localization;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the core services of Expenses.
/// </summary>
public static class ExpensesCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the stores, managers and handlers of expense categories, policies, mileage rates and reports, the report
    /// service, the policy evaluator, the access service and the report number series.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddExpensesCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpContextAccessor();
        services.AddCatalog<ExpenseReport, ExpenseReportStore, ExpenseReportHandler>();
        services.AddCatalog<ExpenseCategory, ExpenseCategoryStore, ExpenseCategoryHandler>();
        services.AddCatalog<ExpensePolicy, ExpensePolicyStore, ExpensePolicyHandler>();
        services.AddCatalog<MileageRate, MileageRateStore, MileageRateHandler>();

        services.TryAddScoped<IExpenseAccessService, DefaultExpenseAccessService>();
        services.TryAddScoped<IExpensePolicyEvaluator, DefaultExpensePolicyEvaluator>();
        services.TryAddScoped<ExpenseItemEditor>();
        services.TryAddScoped<IExpenseReportService, DefaultExpenseReportService>();
        services.AddLazy<IExpenseReportService>();

        services.AddNumberSequence();
        services.AddNumberSeries(ExpensesConstants.ReportNumberSeries, LocalizationSource.Create("Expense reports", typeof(ExpensesCoreServiceCollectionExtensions)), new NumberSeriesFormat("EXP-{seq:00000}", 1));

        return services;
    }

    private static IServiceCollection AddCatalog<TModel, TStore, THandler>(this IServiceCollection services)
        where TModel : CrestApps.Core.Models.CatalogItem, new()
        where TStore : class, ICatalog<TModel>
        where THandler : class, ICatalogEntryHandler<TModel>
    {
        services.TryAddScoped<TStore>();
        services.TryAddScoped<ICatalog<TModel>>(provider => provider.GetRequiredService<TStore>());
        services.TryAddScoped<ICatalogManager<TModel>>(provider => new CatalogManager<TModel>(
            provider.GetRequiredService<TStore>(),
            provider.GetServices<ICatalogEntryHandler<TModel>>(),
            provider.GetRequiredService<ILogger<CatalogManager<TModel>>>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TModel>, THandler>());

        return services;
    }
}
