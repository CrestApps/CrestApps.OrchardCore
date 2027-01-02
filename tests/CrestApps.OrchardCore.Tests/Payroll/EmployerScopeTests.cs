using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Controllers;
using CrestApps.OrchardCore.Payroll.Core;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.DataSources;
using CrestApps.OrchardCore.Payroll.Drivers;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Payroll.ViewModels;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Workforce;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DataSources;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// Employers and the payroll scope: a payroll clerk of one employer opens only its pages and reads only its people's
/// data, while one with the global permission sees every employer.
/// </summary>
public sealed class EmployerScopeTests
{
    [Fact]
    public async Task Scope_IsEveryEmployer_WithTheGlobalPermission_AndTheirOwn_WithAPerEmployerOne()
    {
        await using var harness = await CreateHarnessAsync();
        var (contoso, fabrikam) = await AddEmployersAsync(harness);

        var admin = CalendarTestHarness.User("admin", PayrollPermissions.PreparePayRuns.Name);
        var clerk = CalendarTestHarness.User("clerk", PayrollPermissionTemplates.For(PayrollPermissions.PreparePayRuns, contoso.ItemId).Name);
        var nobody = CalendarTestHarness.User("nobody");

        var (adminScope, clerkScope, nobodyScope, clerkMayPrepareFabrikam, clerkMayViewContoso) = await harness.RunAsync(async services =>
        {
            var scope = services.GetRequiredService<IPayrollScopeService>();

            return (
                await scope.GetScopeAsync(admin, PayrollPermissions.PreparePayRuns),
                await scope.GetScopeAsync(clerk, PayrollPermissions.PreparePayRuns),
                await scope.GetScopeAsync(nobody, PayrollPermissions.PreparePayRuns),
                await scope.AuthorizeAsync(clerk, PayrollPermissions.PreparePayRuns, fabrikam.ItemId),
                await scope.AuthorizeAsync(clerk, PayrollPermissions.ViewPayRuns, contoso.ItemId));
        }, commit: false);

        Assert.True(adminScope.All);
        Assert.False(clerkScope.All);
        Assert.Equal([contoso.ItemId], clerkScope.EmployerIds);
        Assert.True(nobodyScope.IsEmpty);
        Assert.False(clerkMayPrepareFabrikam);

        // Preparing pay runs for an employer implies seeing them, for that employer only.
        Assert.True(clerkMayViewContoso);
    }

    [Fact]
    public async Task EmployerPages_AClerkOfOneEmployer_SeesOnlyIt_AndIsRefusedTheOther()
    {
        await using var harness = await CreateHarnessAsync();
        var (contoso, fabrikam) = await AddEmployersAsync(harness);
        var clerk = CalendarTestHarness.User("clerk", PayrollPermissionTemplates.For(PayrollPermissions.ManagePayrollSettings, contoso.ItemId).Name);
        var admin = CalendarTestHarness.User("admin", PayrollPermissions.ManagePayrollSettings.Name);

        var (clerkList, clerkOther, clerkOwn, clerkCreate, clerkDelete, adminList) = await harness.RunAsync(async services => (
            await Controller(services, clerk).Index(),
            await Controller(services, clerk).Edit(fabrikam.ItemId),
            await Controller(services, clerk).Edit(contoso.ItemId),
            await Controller(services, clerk).Create(),
            await Controller(services, clerk).Delete(contoso.ItemId),
            await Controller(services, admin).Index()), commit: false);

        var listed = Assert.IsType<EmployersIndexViewModel>(Assert.IsType<ViewResult>(clerkList).Model);

        Assert.Equal([contoso.ItemId], listed.Employers.Select(employer => employer.ItemId));
        Assert.False(listed.CanAdd);
        Assert.IsType<ForbidResult>(clerkOther);
        Assert.IsType<ViewResult>(clerkOwn);
        Assert.IsType<ForbidResult>(clerkCreate);
        Assert.IsType<ForbidResult>(clerkDelete);
        Assert.Equal(2, Assert.IsType<EmployersIndexViewModel>(Assert.IsType<ViewResult>(adminList).Model).Employers.Count);
    }

    [Fact]
    public async Task PayInputs_AClerkOfOneEmployer_ReadsOnlyItsPeople_AndOneOfNoneReadsNothing()
    {
        await using var harness = await CreateHarnessAsync(services =>
        {
            services.AddScoped<IPayInputService>(_ => new FixedInputs());
            services.AddScoped<IPayrollEmployeeDirectory>(_ => new FixedDirectory());
        });
        var (contoso, _) = await AddEmployersAsync(harness);

        FixedDirectory.Contoso = contoso.ItemId;

        var clerk = CalendarTestHarness.User("clerk", PayrollPermissionTemplates.For(PayrollPermissions.ExportPayrollData, contoso.ItemId).Name);
        var admin = CalendarTestHarness.User("admin", PayrollPermissions.ExportPayrollData.Name);
        var other = CalendarTestHarness.User("other", PayrollPermissions.PreparePayRuns.Name);

        var clerkRows = await ReadAsync(harness, clerk);
        var adminRows = await ReadAsync(harness, admin);
        var otherRows = await ReadAsync(harness, other);

        Assert.Equal(["ana"], clerkRows);
        Assert.Equal(["ana", "ben"], adminRows.Order(StringComparer.Ordinal));
        Assert.Empty(otherRows);
    }

    [Fact]
    public async Task Employer_NeedsAUniqueName_AThreeLetterCurrency_AndAJurisdictionPerRegistration()
    {
        await using var harness = await CreateHarnessAsync();

        await AddEmployersAsync(harness);

        var (duplicate, currency, registration, valid) = await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IEmployerManager>();

            async Task<bool> ValidAsync(Action<Employer> configure)
            {
                var employer = await manager.NewAsync();

                configure(employer);

                return (await manager.ValidateAsync(employer)).Succeeded;
            }

            return (
                await ValidAsync(employer => employer.Name = "contoso"),
                await ValidAsync(employer => { employer.Name = "Northwind"; employer.Currency = "US"; }),
                await ValidAsync(employer => { employer.Name = "Northwind"; employer.Registrations = [new EmployerTaxRegistration { Agency = "IRS" }]; }),
                await ValidAsync(employer => { employer.Name = "Northwind"; employer.Currency = "usd"; employer.Registrations = [new EmployerTaxRegistration { Jurisdiction = "us" }]; employer.TaxValues = [new EmployerTaxValue { TaxCode = "us-tx-sui", Rates = [new DatedRate { EffectiveFrom = new DateOnly(2026, 1, 1), Rate = 2.7m }] }]; }));
        }, commit: false);

        Assert.False(duplicate);
        Assert.False(currency);
        Assert.False(registration);
        Assert.True(valid);
    }

    [Fact]
    public void RegistrationRows_OfTheSameAccount_AreOneRegistration()
    {
        var registrations = EmployerDisplayDriver.ReadRegistrations(
        [
            new EmployerRegistrationRow { Jurisdiction = "us-ca", Agency = "EDD", AccountId = "123", DepositFrequency = "Quarterly" },
            new EmployerRegistrationRow { Jurisdiction = "US-CA", Agency = "EDD", AccountId = "123" },
            new EmployerRegistrationRow { Jurisdiction = "US", Agency = "IRS", AccountId = "12-3456789", DepositFrequency = "Monthly" },
            new EmployerRegistrationRow(),
        ]);

        Assert.Equal(["US-CA", "US"], registrations.Select(item => item.Jurisdiction));
        Assert.Equal("Quarterly", registrations[0].DepositFrequency);
    }

    [Fact]
    public void TaxValueRows_AreOneEntryPerTax_WithItsDatedValues()
    {
        var driver = new EmployerDisplayDriver(null, null, null, null, null, null, null, null, RecipeRoundTrip.Localizer<EmployerDisplayDriver>());

        var values = driver.ReadTaxValues(
        [
            new EmployerTaxValueRow { TaxCode = "us-tx-sui", Rate = "2.7", From = new DateOnly(2026, 1, 1) },
            new EmployerTaxValueRow { TaxCode = "CA-EI-ER", Rate = "1.162", From = new DateOnly(2026, 1, 1) },
            new EmployerTaxValueRow { TaxCode = "US-TX-SUI", Rate = "3.1", From = new DateOnly(2027, 1, 1) },
            new EmployerTaxValueRow { TaxCode = "US-TX-SUI" },
            new EmployerTaxValueRow(),
        ], null);

        Assert.Equal(["US-TX-SUI", "CA-EI-ER"], values.Select(value => value.TaxCode));
        Assert.Equal(2.7m, values[0].RateOn(new DateOnly(2026, 6, 1)));
        Assert.Equal(3.1m, values[0].RateOn(new DateOnly(2027, 6, 1)));
        Assert.Null(values[0].RateOn(new DateOnly(2025, 6, 1)));
        Assert.Equal(1.162m, values[1].RateOn(new DateOnly(2026, 6, 1)));
    }

    [Fact]
    public void LegacyRegistrationRates_MoveToTheTaxesWhoseRulesReadThem()
    {
        static IncomeTaxRule Rule(string code, string jurisdiction, string category, int year, string payerValue = IncomeTaxPayerValueKinds.Rate)
            => new() { TaxCode = code, Jurisdiction = jurisdiction, Category = category, PayerValue = payerValue, EffectiveFrom = new DateOnly(year, 1, 1) };

#pragma warning disable CS0618 // The test writes rates the way registrations kept them before.
        var employer = new Employer
        {
            Registrations =
            [
                new EmployerTaxRegistration { Jurisdiction = "US-MI", AccountId = "WH-1", Categories = [IncomeTaxCategories.IncomeTax] },
                new EmployerTaxRegistration { Jurisdiction = "US-MI", AccountId = "UI-1", Categories = [IncomeTaxCategories.Unemployment], Rates = [new DatedRate { EffectiveFrom = new DateOnly(2026, 1, 1), Rate = 2.7m }] },
                new EmployerTaxRegistration { Jurisdiction = "us-tx", AccountId = "99", Rates = [new DatedRate { EffectiveFrom = new DateOnly(2025, 1, 1), Rate = 3.1m }, new DatedRate { EffectiveFrom = new DateOnly(2026, 1, 1), Rate = 2.9m }] },
                new EmployerTaxRegistration { Jurisdiction = "US-CA", AccountId = "123", Rates = [new DatedRate { EffectiveFrom = new DateOnly(2026, 1, 1), Rate = 3.4m }] },
            ],
            TaxValues = [new EmployerTaxValue { TaxCode = "US-TX-SUI", Rates = [new DatedRate { EffectiveFrom = new DateOnly(2026, 1, 1), Rate = 2.5m }] }],
        };
        List<IncomeTaxRule> rules =
        [
            Rule("US-MI-SUI", "US-MI", IncomeTaxCategories.Unemployment, 2026),
            Rule("US-MI-OA", "US-MI", IncomeTaxCategories.Unemployment, 2026),
            Rule("US-MI-SIT", "US-MI", IncomeTaxCategories.IncomeTax, 2026, payerValue: null),
            Rule("US-TX-SUI", "US-TX", IncomeTaxCategories.Unemployment, 2025),
            Rule("US-TX-SUI", "US-TX", IncomeTaxCategories.Unemployment, 2026),
            Rule("CA-EI-ER", "CA", IncomeTaxCategories.SocialInsurance, 2026, IncomeTaxPayerValueKinds.Multiplier),
        ];

        var move = EmployerTaxValues.MoveLegacyRates(employer, rules);

        // Michigan's unemployment account fed both unemployment taxes; Texas's one rule of two years gets both of its
        // rates, but keeps a rate already kept for the tax on the same day; no rule read California's.
        Assert.Equal(["US-TX-SUI", "US-MI-SUI", "US-MI-OA"], employer.TaxValues.Select(value => value.TaxCode));
        Assert.Equal(2.7m, employer.TaxValues[1].RateOn(new DateOnly(2026, 6, 1)));
        Assert.Equal(2.7m, employer.TaxValues[2].RateOn(new DateOnly(2026, 6, 1)));
        Assert.Equal(3.1m, employer.TaxValues[0].RateOn(new DateOnly(2025, 6, 1)));
        Assert.Equal(2.5m, employer.TaxValues[0].RateOn(new DateOnly(2026, 6, 1)));
        Assert.Equal(["US-CA"], move.Dropped);
        Assert.Equal(3, move.Moved);
        Assert.All(employer.Registrations, registration => Assert.Null(registration.Rates));

        // Nothing left to move.
        Assert.False(EmployerTaxValues.MoveLegacyRates(employer, rules).Changed);
#pragma warning restore CS0618
    }

    [Fact]
    public async Task AnEmployersRecipeWithRegistrationRates_ImportsThemAsTaxValues_AndTheyAreValidated()
    {
        var rules = new Mock<IIncomeTaxRuleManager>();

        rules.Setup(manager => manager.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new IncomeTaxRule { TaxCode = "US-TX-SUI", Jurisdiction = "US-TX", Category = IncomeTaxCategories.Unemployment, PayerValue = IncomeTaxPayerValueKinds.Rate, EffectiveFrom = new DateOnly(2026, 1, 1) },
            new IncomeTaxRule { TaxCode = "CA-EI-ER", Jurisdiction = "CA", Category = IncomeTaxCategories.SocialInsurance, PayerValue = IncomeTaxPayerValueKinds.Multiplier, EffectiveFrom = new DateOnly(2026, 1, 1) },
        ]);

        var services = new ServiceCollection().AddSingleton(rules.Object).BuildServiceProvider();
        var handler = new EmployerHandler(null, new TestClock(new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc)), services, Microsoft.Extensions.Logging.Abstractions.NullLogger<EmployerHandler>.Instance, new CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<EmployerHandler>());
        var employer = new Employer();

        // A recipe exported before rates were kept by tax code.
        await handler.InitializingAsync(new CrestApps.Core.Models.InitializingContext<Employer>(employer, JsonNode.Parse("""
            {
              "Name": "Contoso",
              "Registrations": [
                { "Jurisdiction": "US-TX", "AccountId": "99-999999-9", "Rates": [ { "EffectiveFrom": "2026-01-01", "Rate": 2.7 } ] }
              ]
            }
            """)), TestContext.Current.CancellationToken);

        var value = Assert.Single(employer.TaxValues);

        Assert.Equal("US-TX-SUI", value.TaxCode);
        Assert.Equal(2.7m, value.RateOn(new DateOnly(2026, 6, 1)));

        async Task<IReadOnlyList<string>> ErrorsAsync(params EmployerTaxValue[] values)
        {
            // No name, so the handler needs no store: only the tax values' errors are read.
            var candidate = new Employer { TaxValues = [.. values] };
            var context = new CrestApps.Core.Models.ValidatingContext<Employer>(candidate);

            await handler.ValidatingAsync(context, TestContext.Current.CancellationToken);

            return [.. context.Result.Errors.Where(error => error.MemberNames.Contains(nameof(Employer.TaxValues))).Select(error => error.ErrorMessage)];
        }

        static EmployerTaxValue Value(string code, decimal rate, DateOnly? from = null)
            => new() { TaxCode = code, Rates = [new DatedRate { EffectiveFrom = from ?? new DateOnly(2026, 1, 1), Rate = rate }] };

        Assert.Empty(await ErrorsAsync(Value("US-TX-SUI", 2.7m), Value("CA-EI-ER", 1.162m)));
        Assert.Single(await ErrorsAsync(Value("US-TX-SUI", 120m)));
        Assert.Single(await ErrorsAsync(Value("CA-EI-ER", 0m)));
        Assert.Single(await ErrorsAsync(Value("US-TX-SUI", 2.7m, default(DateOnly))));
        Assert.Single(await ErrorsAsync(Value("US-TX-SUI", 2.7m), Value("us-tx-sui", 3m)));
        Assert.Single(await ErrorsAsync(new EmployerTaxValue { TaxCode = "US-TX-SUI", Rates = [new DatedRate { EffectiveFrom = new DateOnly(2026, 1, 1), Rate = 2.7m }, new DatedRate { EffectiveFrom = new DateOnly(2026, 1, 1), Rate = 2.9m }] }));
    }

    [Fact]
    public async Task PermissionProviders_ListTheGlobalPermissions_AndWithMultipleEmployersEachEmployersOwn()
    {
        await using var harness = await CreateHarnessAsync();
        var (contoso, _) = await AddEmployersAsync(harness);

        var global = await harness.RunAsync(async services =>
            (await ActivatorUtilities.CreateInstance<PayrollPermissionProvider>(services).GetPermissionsAsync()).Select(permission => permission.Name).ToList(), commit: false);
        var names = await harness.RunAsync(async services =>
            (await ActivatorUtilities.CreateInstance<PayrollEmployerPermissionProvider>(services).GetPermissionsAsync()).Select(permission => permission.Name).ToList(), commit: false);
        var parsed = PayrollPermissionTemplates.Parse($"PreparePayRuns_{contoso.ItemId}");

        // The company's own payroll lists no copy per employer; Multiple Employers lists them.
        Assert.Contains(PayrollPermissions.PreparePayRuns.Name, global);
        Assert.DoesNotContain($"PreparePayRuns_{contoso.ItemId}", global);
        Assert.Contains($"PreparePayRuns_{contoso.ItemId}", names);
        Assert.Contains($"ExportPayrollData_{contoso.ItemId}", names);
        Assert.Equal((PayrollPermissions.PreparePayRuns.Name, contoso.ItemId), (parsed.Value.Permission.Name, parsed.Value.EmployerId));
        Assert.DoesNotContain($"ViewOwnPay_{contoso.ItemId}", names);
    }

    [Fact]
    public void SampleRolesRecipe_GrantsOnlyPermissionsPayrollDeclares_AndTheAdminPanel()
    {
        var path = Path.Combine(FindRepositoryRoot(), "src", "Modules", "CrestApps.OrchardCore.Payroll", "Recipes", "payroll-sample-roles.recipe.json");
        var recipe = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var known = PayrollPermissions.Payroll.Append(PayrollPermissions.ManagePaySetup).Append(StaffPermissions.ViewStaff).Append(global::OrchardCore.Admin.AdminPermissions.AccessAdminPanel).Select(permission => permission.Name).ToHashSet(StringComparer.Ordinal);
        var roles = recipe["steps"]!.AsArray().Single(step => step!["name"]!.GetValue<string>() == "Roles")!["Roles"]!.AsArray();
        var clerk = roles.Single(role => role!["Name"]!.GetValue<string>() == "Payroll clerk")!["Permissions"]!.AsArray().Select(node => node!.GetValue<string>());

        Assert.All(roles.SelectMany(role => role!["Permissions"]!.AsArray()), permission => Assert.Contains(permission!.GetValue<string>(), known));
        Assert.DoesNotContain(PayrollPermissions.ApprovePayRuns.Name, clerk);

        // Someone who left is found, for a final pay, only by who may view staff.
        Assert.Contains(StaffPermissions.ViewStaff.Name, clerk);

        // Every payroll page is in the admin: a role without the admin panel opens none of them.
        Assert.All(roles, role => Assert.Contains(global::OrchardCore.Admin.AdminPermissions.AccessAdminPanel.Name, role!["Permissions"]!.AsArray().Select(node => node!.GetValue<string>())));
    }

    private static Task<CalendarTestHarness> CreateHarnessAsync(Action<IServiceCollection> configure = null)
        => WorkforceTests.CreateAsync(
            services =>
            {
                services.AddPayrollCore();
                services.AddPayrollHandlers();
                configure?.Invoke(services);
            },
            PayrollIndexSchema.CreateAsync,
            PayrollIndexSchema.Providers());

    [Fact]
    public async Task PayInputs_LeaveOutAPersonAlsoPaidByAnotherEmployer_AndOnlyTheirRecordsAreMarkedExported()
    {
        await using var harness = await CreateHarnessAsync(services =>
        {
            services.AddScoped<IPayInputService>(_ => new FixedInputs());
            services.AddScoped<IPayrollEmployeeDirectory>(_ => new TwoEmployerDirectory());
        });
        var (contoso, fabrikam) = await AddEmployersAsync(harness);

        // Ana is paid by Contoso; Ben by Contoso and Fabrikam. An input doesn't say which employer it is for.
        TwoEmployerDirectory.Contoso = contoso.ItemId;
        TwoEmployerDirectory.Fabrikam = fabrikam.ItemId;

        var clerk = CalendarTestHarness.User("clerk", PayrollPermissionTemplates.For(PayrollPermissions.ExportPayrollData, contoso.ItemId).Name);
        var admin = CalendarTestHarness.User("admin", PayrollPermissions.ExportPayrollData.Name);

        Assert.Equal(["ana"], await ReadAsync(harness, clerk));
        Assert.Equal(["ana", "ben"], await ReadAsync(harness, admin));

        // A pipeline fed Ben's record too marks only what the data set gives its publisher.
        PayInputReference[] sources = [new("Timesheet", "ana"), new("Timesheet", "ben")];
        var (clerkMarks, adminMarks) = await harness.RunAsync(async services => (
            (await CrestApps.OrchardCore.Payroll.DataPipelines.MarkPayInputsExportedStep.AllowedAsync(services, clerk, sources, TestContext.Current.CancellationToken)).ToArray(),
            (await CrestApps.OrchardCore.Payroll.DataPipelines.MarkPayInputsExportedStep.AllowedAsync(services, admin, sources, TestContext.Current.CancellationToken)).ToArray()), commit: false);

        Assert.Equal([new PayInputReference("Timesheet", "ana")], clerkMarks);
        Assert.Equal(sources, adminMarks);
    }

    private static async Task<(Employer Contoso, Employer Fabrikam)> AddEmployersAsync(CalendarTestHarness harness)
    {
        async Task<Employer> AddAsync(string name)
            => await harness.RunAsync(async services =>
            {
                var manager = services.GetRequiredService<IEmployerManager>();
                var employer = await manager.NewAsync();

                employer.Name = name;
                employer.Currency = "USD";
                await manager.CreateAsync(employer);

                return employer;
            });

        return (await AddAsync("Contoso"), await AddAsync("Fabrikam"));
    }

    private static EmployersController Controller(IServiceProvider services, ClaimsPrincipal user)
    {
        var displayManager = new Mock<IDisplayManager<Employer>>();

        displayManager
            .Setup(manager => manager.BuildEditorAsync(It.IsAny<Employer>(), It.IsAny<IUpdateModel>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(Mock.Of<IShape>());

        return new EmployersController(
            services.GetRequiredService<IEmployerManager>(),
            services.GetRequiredService<EmployerStore>(),
            services.GetRequiredService<IPayrollScopeService>(),
            [],
            services.GetRequiredService<IAuthorizationService>(),
            Mock.Of<IUpdateModelAccessor>(),
            displayManager.Object,
            Mock.Of<INotifier>(),
            new CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughHtmlLocalizer<EmployersController>(),
            new CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<EmployersController>())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = user,
                    RequestServices = new ServiceCollection()
                        .AddSingleton(Mock.Of<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionaryFactory>())
                        .AddSingleton<Microsoft.AspNetCore.Mvc.ModelBinding.IModelMetadataProvider, Microsoft.AspNetCore.Mvc.ModelBinding.EmptyModelMetadataProvider>()
                        .BuildServiceProvider(),
                },
            },
        };
    }

    private static Task<string[]> ReadAsync(CalendarTestHarness harness, ClaimsPrincipal user)
        => harness.RunAsync(async services =>
        {
            var dataSet = ActivatorUtilities.CreateInstance<PayInputsDataSet>(services);
            var source = new PayrollDataSource([dataSet]);
            var table = await source.ReadRowsAsync(new DataSourceQuery
            {
                DataSet = PayrollConstants.PayInputsDataSetName,
                Fields = new HashSet<string>(StringComparer.Ordinal),
                MaxRows = 100,
                Context = new DataSourceContext { User = user },
            }, 100, TestContext.Current.CancellationToken);
            var staff = table.Fields.ToList().FindIndex(field => field.Name == "StaffMemberId");

            return table.Rows.Select(row => (string)row[staff]).ToArray();
        }, commit: false);

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }

    private sealed class FixedInputs : IPayInputService
    {
        public Task<IReadOnlyList<PayInput>> GetInputsAsync(PayInputQuery query, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<PayInput>>(
            [
                .. new[] { "ana", "ben" }
                    .Where(staff => query.StaffMemberIds is not { Count: > 0 } || query.StaffMemberIds.Contains(staff))
                    .Select(staff => new PayInput { SourceKind = "Timesheet", SourceId = staff, StaffMemberId = staff, Hours = 8 }),
            ]);

        public Task MarkConsumedAsync(PayInputConsumption consumption, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task ReleaseAsync(PayInputConsumption consumption, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class TwoEmployerDirectory : IPayrollEmployeeDirectory
    {
        public static string Contoso { get; set; }

        public static string Fabrikam { get; set; }

        public Task<IReadOnlySet<string>> GetStaffMemberIdsAsync(IReadOnlyCollection<string> employerIds, CancellationToken cancellationToken = default)
        {
            var staff = new HashSet<string>(StringComparer.Ordinal);

            if (employerIds.Contains(Contoso))
            {
                staff.UnionWith(["ana", "ben"]);
            }

            if (employerIds.Contains(Fabrikam))
            {
                staff.Add("ben");
            }

            return Task.FromResult<IReadOnlySet<string>>(staff);
        }
    }

    private sealed class FixedDirectory : IPayrollEmployeeDirectory
    {
        public static string Contoso { get; set; }

        public Task<IReadOnlySet<string>> GetStaffMemberIdsAsync(IReadOnlyCollection<string> employerIds, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(employerIds.Contains(Contoso) ? ["ana"] : [], StringComparer.Ordinal));
    }
}
