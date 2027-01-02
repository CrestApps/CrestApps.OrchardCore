using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers what modules add to Pay Setup.
/// </summary>
public static class PaySetupServiceCollectionExtensions
{
    /// <summary>
    /// Adds a kind of pay code, offered in the pay code editor.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="name">The kind's stored name.</param>
    /// <param name="displayName">The kind's name.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPayCodeKind(this IServiceCollection services, string name, LocalizationSource displayName)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(name);

        services.Configure<PayCodeKindOptions>(options => options.Kinds[name] = displayName);

        return services;
    }

    /// <summary>
    /// Adds a usage of pay schedules and pay codes, which keeps them from being deleted while used.
    /// </summary>
    /// <typeparam name="TUsage">The usage.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPaySetupUsage<TUsage>(this IServiceCollection services)
        where TUsage : class, IPaySetupUsage
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPaySetupUsage, TUsage>());

        return services;
    }

    /// <summary>
    /// Adds a box of a tax form that a pay code's amounts can go to.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="name">The stored name; it never changes.</param>
    /// <param name="displayName">What people see.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPayrollFormBox(this IServiceCollection services, string name, LocalizationSource displayName)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(name);

        return services.Configure<PayrollFormBoxOptions>(options =>
        {
            options.Boxes.RemoveAll(box => box.Name == name);
            options.Boxes.Add(new PayrollFormBox(name, displayName));
        });
    }

    /// <summary>
    /// Adds a tax form a country pack prepares from the final statements.
    /// </summary>
    /// <typeparam name="TForm">The form.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPayrollFilingForm<TForm>(this IServiceCollection services)
        where TForm : class, IPayrollFilingForm
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPayrollFilingForm, TForm>());

        return services;
    }

    /// <summary>
    /// Adds a source of pay inputs, read by pay runs and by the Pay Inputs data set.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPayInputSource<TSource>(this IServiceCollection services)
        where TSource : class, IPayInputSource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPayInputSource, TSource>());

        return services;
    }

    /// <summary>
    /// Registers a source of the balances a pay statement shows, such as time off.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPayStatementBalanceSource<TSource>(this IServiceCollection services)
        where TSource : class, IPayStatementBalanceSource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPayStatementBalanceSource, TSource>());

        return services;
    }

    /// <summary>
    /// Registers a source of what is wrong with a pay run, such as time sheets that are not approved.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPayRunIssueSource<TSource>(this IServiceCollection services)
        where TSource : class, IPayRunIssueSource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPayRunIssueSource, TSource>());

        return services;
    }
}
