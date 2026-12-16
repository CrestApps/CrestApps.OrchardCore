using System.Security.Claims;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Taxation.AI;

/// <summary>
/// Runs the Taxation AI tools on the tax returns harness as a chat does: one scope per tool call (one chat message), the
/// caller from <see cref="IUserAccessor"/>, permissions from the caller's claims. Today is 2 November 2026; the Michigan
/// registration files monthly, due the 20th of the month after, and its returns hold 1,000 USD of taxable sales with 60 USD
/// of tax and 50 USD of purchases with 3 USD of use tax.
/// </summary>
internal static class TaxationToolTestContext
{
    public const string RegistrationId = "4tr00000000000000000000001";

    public const string RegistrationNumber = "MI-0001";

    /// <summary>
    /// Builds the harness: the registration, Tax Returns and E-Filing, and the generic return form.
    /// </summary>
    public static async Task<CalendarTestHarness> CreateHarnessAsync(Action<IServiceCollection> configure = null)
    {
        var harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                var registrations = new InMemoryMerchantTaxRegistrationStore();

                registrations.CreateAsync(new MerchantTaxRegistration
                {
                    ItemId = RegistrationId,
                    Name = "Michigan sales tax",
                    JurisdictionId = "us-mi",
                    RegistrationNumber = RegistrationNumber,
                    Filing = new TaxFilingSchedule { Frequency = TaxFilingFrequencies.Monthly },
                }).AsTask().GetAwaiter().GetResult();

                services.AddSingleton<IMerchantTaxRegistrationStore>(registrations);
                services.AddSingleton<ILocalClock>(new FixedOffsetLocalClock(() => CalendarTestHarness.Now, TimeSpan.FromHours(-5)));
                services.AddTaxReturnsCore();
                services.AddEFilingCore();
                services.AddScoped<ICatalogEntryHandler<TaxReturn>, TaxReturnHandler>();
                services.AddScoped<ICatalogEntryHandler<EFileSubmission>, EFileSubmissionHandler>();
                services.AddSingleton<ITaxReturnDataProvider, FixedDataProvider>();
                services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TaxForm>, TaxFormHandler>());
                services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TaxForm>, SalesTaxFormHandler>());

                configure?.Invoke(services);
            },
            async schemaBuilder =>
            {
                await TaxReturnIndexSchema.CreateAsync(schemaBuilder);
                await EFileSubmissionIndexSchema.CreateAsync(schemaBuilder);
                await TaxFormIndexSchema.CreateAsync(schemaBuilder);
            },
            indexProviders: [new TaxReturnIndexProvider(), new EFileSubmissionIndexProvider(), new TaxFormIndexProvider()],
            collections: [TaxationConstants.TaxReturnsCollectionName, TaxationConstants.TaxFormsCollectionName]);

        await SalesTaxFormRecipes.SeedAsync(harness);

        return harness;
    }

    /// <summary>
    /// A signed-in caller with the given permissions.
    /// </summary>
    public static ClaimsPrincipal Caller(params string[] permissions)
        => CalendarTestHarness.User("filer", permissions);

    /// <summary>
    /// Nobody signed in.
    /// </summary>
    public static ClaimsPrincipal Anonymous()
        => new(new ClaimsIdentity());

    /// <summary>
    /// Invokes a tool in its own scope, as one chat message, and commits what it saved.
    /// </summary>
    public static Task<string> InvokeAsync(CalendarTestHarness harness, AIFunction tool, Dictionary<string, object> values, ClaimsPrincipal caller)
        => harness.RunAsync(async services =>
        {
            var overlay = new Overlay(services, new Dictionary<Type, object>
            {
                [typeof(IUserAccessor)] = new CallerAccessor(caller),
            });

            return (await tool.InvokeAsync(new AIFunctionArguments(values) { Services = overlay }, TestContext.Current.CancellationToken))?.ToString();
        });

    /// <summary>
    /// Invokes several tools in one scope, as the tool calls of one chat message, and commits what they saved.
    /// </summary>
    public static Task<List<string>> InvokeInOneMessageAsync(CalendarTestHarness harness, ClaimsPrincipal caller, params (AIFunction Tool, Dictionary<string, object> Values)[] calls)
        => harness.RunAsync(async services =>
        {
            var overlay = new Overlay(services, new Dictionary<Type, object>
            {
                [typeof(IUserAccessor)] = new CallerAccessor(caller),
            });
            var answers = new List<string>();

            foreach (var (tool, values) in calls)
            {
                answers.Add((await tool.InvokeAsync(new AIFunctionArguments(values) { Services = overlay }, TestContext.Current.CancellationToken))?.ToString());
            }

            return answers;
        });

    /// <summary>
    /// Prepares October 2026 through the service and returns its id.
    /// </summary>
    public static async Task<string> PrepareOctoberAsync(CalendarTestHarness harness, bool ready = false)
    {
        var user = Caller(TaxationPermissions.FileTaxReturns.Name);
        var prepared = await harness.RunAsync(services => services.GetRequiredService<ITaxReturnService>().PrepareAsync(RegistrationId, "2026-10", annualReconciliation: false, user));

        Assert.True(prepared.Succeeded, string.Join(" ", prepared.Errors));

        if (ready)
        {
            await harness.RunAsync(async services =>
            {
                var taxReturn = await services.GetRequiredService<ITaxReturnManager>().FindByIdAsync(prepared.Return.ItemId);

                Assert.True((await services.GetRequiredService<ITaxReturnService>().MarkReadyAsync(taxReturn, user)).Succeeded);
            });
        }

        return prepared.Return.ItemId;
    }

    /// <summary>
    /// Reads a return as stored.
    /// </summary>
    public static Task<TaxReturn> FindAsync(CalendarTestHarness harness, string id)
        => harness.RunAsync(async services => await services.GetRequiredService<ITaxReturnManager>().FindByIdAsync(id), commit: false);

    private sealed class FixedDataProvider : ITaxReturnDataProvider
    {
        public string Name
            => nameof(FixedDataProvider);

        public Task ContributeAsync(TaxReturnDataContext context, CancellationToken cancellationToken = default)
        {
            context.Return.Currency = "USD";
            context.Lines.Add(new TaxReturnLine { Kind = TaxReturnLineKinds.TaxableSales, TaxType = TaxTypeNames.SalesTax, Amount = 1000m, TaxAmount = 60m });
            context.Lines.Add(new TaxReturnLine { Kind = TaxReturnLineKinds.UseTaxPurchases, TaxType = TaxTypeNames.UseTax, Amount = 50m, TaxAmount = 3m, Source = "Purchases" });

            return Task.CompletedTask;
        }
    }

    private sealed class CallerAccessor(ClaimsPrincipal user) : IUserAccessor
    {
        public ClaimsPrincipal User { get; set; } = user;
    }

    private sealed class Overlay(IServiceProvider inner, IReadOnlyDictionary<Type, object> overrides) : IServiceProvider
    {
        public object GetService(Type serviceType)
            => overrides.TryGetValue(serviceType, out var value) ? value : inner.GetService(serviceType);
    }
}
