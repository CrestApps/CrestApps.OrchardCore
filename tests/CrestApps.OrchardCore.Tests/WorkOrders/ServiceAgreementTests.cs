using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.WorkOrders.Agreements;
using CrestApps.OrchardCore.WorkOrders.Agreements.ViewModels;
using CrestApps.OrchardCore.WorkOrders.Integrations;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.WorkOrders;
using CrestApps.OrchardCore.WorkOrders.Core.Indexes;
using CrestApps.OrchardCore.WorkOrders.Core.Legacy;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.WorkOrders.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using NodaTime;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Security;
using YesSql;
using YesSql.Indexes;
using YesSql.Sql;
using IClock = OrchardCore.Modules.IClock;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.WorkOrders;

/// <summary>
/// Agreements with visits (their Work Orders terms) make the work orders of their visits ahead of time, once each, on the
/// right days across daylight saving changes, and none past their end; their terms are checked by the agreement's own
/// rules; their billable labor counts against the agreement's hours; and the service agreements Work Orders kept move to
/// the Agreements module with the same ids, numbers and terms.
/// </summary>
public sealed class ServiceAgreementTests
{
    private static readonly DateTimeZone _newYork = DateTimeZoneProviders.Tzdb["America/New_York"];

    [Fact]
    public void Occurrences_AreTheDaysInTheLeadTime_AndStopAtTheEnd()
    {
        var agreement = new Agreement { StartDate = new DateOnly(2026, 1, 15) };
        var schedule = new AgreementSchedule { Rule = "FREQ=MONTHLY" };

        Assert.Equal(
            [new LocalDate(2026, 11, 15), new LocalDate(2026, 12, 15)],
            ServiceAgreementScheduler.Occurrences(agreement, schedule, _newYork, new LocalDate(2026, 11, 2), new LocalDate(2026, 12, 31)));

        agreement.EndDate = new DateOnly(2026, 12, 1);

        Assert.Equal([new LocalDate(2026, 11, 15)], ServiceAgreementScheduler.Occurrences(agreement, schedule, _newYork, new LocalDate(2026, 11, 2), new LocalDate(2026, 12, 31)));
    }

    [Fact]
    public void AVisitsDay_FollowsDaylightSaving()
    {
        var agreement = new Agreement { StartDate = new DateOnly(2027, 1, 1) };
        var days = ServiceAgreementScheduler.Occurrences(agreement, new AgreementSchedule { Rule = "FREQ=MONTHLY;BYDAY=2SU" }, _newYork, new LocalDate(2027, 2, 1), new LocalDate(2027, 4, 30)).ToList();

        // The second Sunday of March is the day the clocks go forward.
        Assert.Equal([new LocalDate(2027, 2, 14), new LocalDate(2027, 3, 14), new LocalDate(2027, 4, 11)], days);
        Assert.Equal(new DateTime(2027, 2, 14, 5, 0, 0, DateTimeKind.Utc), ServiceAgreementScheduler.DayOf(days[0], _newYork).StartUtc);
        Assert.Equal(new DateTime(2027, 3, 15, 4, 0, 0, DateTimeKind.Utc), ServiceAgreementScheduler.DayOf(days[1], _newYork).EndUtc);
        Assert.Equal(new DateTime(2027, 4, 11, 4, 0, 0, DateTimeKind.Utc), ServiceAgreementScheduler.DayOf(days[2], _newYork).StartUtc);
    }

    [Fact]
    public async Task TheWorkOrdersOfTheVisits_AreMadeOnce_AheadOfTime()
    {
        await using var setup = await SetupAsync();

        var agreementId = await setup.Harness.RunAsync(services => CreateAgreementAsync(services, setup.TypeId, (agreement, terms) =>
        {
            terms.Schedules = [new AgreementSchedule { Id = "weekly", Name = "Filter check", TypeId = setup.TypeId, Rule = "FREQ=WEEKLY;BYDAY=MO", LeadDays = 14 }];
        }));

        // Monday 2 November 2026: this Monday and the next two are within 14 days.
        var first = await setup.Harness.RunAsync(services => services.GetRequiredService<ServiceAgreementScheduler>().RunAsync());
        var second = await setup.Harness.RunAsync(services => services.GetRequiredService<ServiceAgreementScheduler>().RunAsync());

        Assert.Equal(3, first);
        Assert.Equal(0, second);

        await setup.Harness.RunAsync(async services =>
        {
            var workOrders = (await services.GetRequiredService<WorkOrderStore>().GetAllAsync()).OrderBy(item => item.EarliestUtc).ToList();

            Assert.Equal(3, workOrders.Count);
            Assert.All(workOrders, item =>
            {
                Assert.Equal(WorkOrderSource.Agreement, item.Source);
                Assert.Equal(agreementId, item.AgreementId);
                Assert.Equal(0m, item.AgreedPrice);
                Assert.Equal("Pat", item.Contact.Name);
                Assert.StartsWith("Filter check (SA-00001)", item.Summary, StringComparison.Ordinal);
            });

            // 2 November is after the clocks went back, so the day starts at 5 AM UTC.
            Assert.Equal(new DateTime(2026, 11, 2, 5, 0, 0, DateTimeKind.Utc), workOrders[0].EarliestUtc);
            Assert.Equal(new DateTime(2026, 11, 16, 5, 0, 0, DateTimeKind.Utc), workOrders[2].EarliestUtc);
        });
    }

    [Fact]
    public async Task AnAgreementPastItsEnd_OrNotActive_MakesNoWorkOrders()
    {
        await using var setup = await SetupAsync();

        await setup.Harness.RunAsync(services => CreateAgreementAsync(services, setup.TypeId, (agreement, terms) =>
        {
            agreement.EndDate = new DateOnly(2026, 10, 31);
            terms.Schedules = [new AgreementSchedule { Id = "weekly", TypeId = setup.TypeId, Rule = "FREQ=WEEKLY;BYDAY=MO", LeadDays = 14 }];
        }));
        await setup.Harness.RunAsync(services => CreateAgreementAsync(services, setup.TypeId, (agreement, terms) =>
        {
            agreement.Status = AgreementStatus.Paused;
            terms.Schedules = [new AgreementSchedule { Id = "weekly", TypeId = setup.TypeId, Rule = "FREQ=WEEKLY;BYDAY=MO", LeadDays = 14 }];
        }));

        var made = await setup.Harness.RunAsync(services => services.GetRequiredService<ServiceAgreementScheduler>().RunAsync());

        Assert.Equal(0, made);
    }

    [Fact]
    public void AnAgreedPrice_ReplacesTheTypesBilling()
    {
        var type = new WorkOrderType { BillingMode = WorkOrderBillingMode.TimeAndMaterials };
        var workOrder = new WorkOrder { Lines = [new WorkOrderLine { Kind = WorkOrderLineKind.Labor, QuantityEstimated = 2, UnitPrice = 90, Billable = true }] };

        Assert.Equal(180m, WorkOrderBillingRules.BillableAmount(workOrder, type));

        workOrder.AgreedPrice = 0m;
        Assert.Equal(0m, WorkOrderBillingRules.BillableAmount(workOrder, type));

        workOrder.AgreedPrice = 120m;
        Assert.Equal(120m, WorkOrderBillingRules.BillableAmount(workOrder, new WorkOrderType { BillingMode = WorkOrderBillingMode.NotBillable }));
    }

    [Fact]
    public async Task AnAgreement_IsCheckedBeforeItIsSaved()
    {
        await using var setup = await SetupAsync();

        await setup.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync();

            agreement.Name = "Broken";
            agreement.Status = AgreementStatus.Active;
            agreement.EndDate = agreement.StartDate.AddDays(-1);
            agreement.Put(new WorkOrderAgreementTerms
            {
                Pricing = AgreementPricing.PerVisit,
                Schedules = [new AgreementSchedule { Id = "x", TypeId = setup.TypeId, Rule = "FREQ=SOMETIMES" }],
            });

            var result = await manager.ValidateAsync(agreement);

            Assert.False(result.Succeeded);
            Assert.Equal(3, result.Errors.Count);
        });
    }

    [Theory]
    [InlineData(AgreementPricing.PerVisit, null, 1)]
    [InlineData(AgreementPricing.PerVisit, "USD", 0)]
    [InlineData(AgreementPricing.Included, null, 0)]
    public async Task ThePriceOfAVisit_NeedsTheAgreementsCurrency(AgreementPricing pricing, string currency, int expected)
    {
        // Arrange
        await using var setup = await SetupAsync();

        // Act
        var errors = await setup.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            agreement.Name = "Furnace care";
            agreement.Currency = currency;
            agreement.Put(new WorkOrderAgreementTerms { Pricing = pricing, PricePerVisit = 120 });

            return (await manager.ValidateAsync(agreement, TestContext.Current.CancellationToken)).Errors.Select(error => error.ErrorMessage).ToList();
        }, commit: false);

        // Assert
        Assert.Equal(expected, errors.Count(error => error.StartsWith("Enter the currency", StringComparison.Ordinal)));
        Assert.Equal(expected, errors.Count);
    }

    // The type of the work order bills in USD. What the visit was agreed for stays so when the agreement changes later.
    [Fact]
    public async Task AVisitsPrice_IsBilledInTheCurrencyOfTheAgreement_ItWasAgreedIn()
    {
        // Arrange
        await using var setup = await SetupAsync();
        var agreementId = await setup.Harness.RunAsync(services => CreateAgreementAsync(services, setup.TypeId, (agreement, terms) =>
        {
            agreement.Currency = "EUR";
            terms.Pricing = AgreementPricing.PerVisit;
            terms.PricePerVisit = 120;
            terms.Schedules = [new AgreementSchedule { Id = "today", Name = "Service", TypeId = setup.TypeId, Rule = "FREQ=WEEKLY;BYDAY=MO", LeadDays = 0 }];
        }));
        await setup.Harness.RunAsync(services => services.GetRequiredService<ServiceAgreementScheduler>().RunAsync());
        await setup.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.FindByIdAsync(agreementId);
            agreement.Currency = "GBP";
            await manager.UpdateAsync(agreement);

            return true;
        });

        // Act
        await CompleteAsync(setup, await setup.Harness.RunAsync(async services => Assert.Single(await services.GetRequiredService<WorkOrderStore>().GetAllAsync()).ItemId, commit: false));

        // Assert
        Assert.Equal([(120m, "EUR")], setup.Billed);
    }

    // One made before visits kept their currency, one of an agreement that has none, and one no agreement priced.
    [Theory]
    [InlineData("EUR", true, "EUR")]
    [InlineData(null, true, "USD")]
    [InlineData("EUR", false, "USD")]
    public async Task AVisitThatDoesntKeepItsCurrency_TakesTheAgreements_AndElseItsTypes(string currency, bool isAgreed, string expected)
    {
        // Arrange
        await using var setup = await SetupAsync();
        var agreementId = await setup.Harness.RunAsync(services => CreateAgreementAsync(services, setup.TypeId, (agreement, _) => agreement.Currency = currency));
        var id = await setup.Harness.RunAsync(async services =>
        {
            var service = services.GetRequiredService<WorkOrderService>();
            var workOrder = await service.NewAsync(setup.TypeId);
            workOrder.Summary = "Furnace";
            workOrder.CustomerId = "customer-1";
            workOrder.AgreementId = agreementId;
            workOrder.AgreedPrice = isAgreed ? 120 : null;
            var created = await service.CreateAsync(workOrder, "dispatcher");
            Assert.Empty(created.Errors);

            return workOrder.ItemId;
        });

        // Act
        await CompleteAsync(setup, id);

        // Assert
        Assert.Equal([(isAgreed ? 120m : 150m, expected)], setup.Billed);
    }

    [Fact]
    public async Task AScheduleWithItsOwnAssets_UsesThem_AndTheOthersTheAgreements()
    {
        await using var setup = await SetupAsync();

        await setup.Harness.RunAsync(services => CreateAgreementAsync(services, setup.TypeId, (agreement, terms) =>
        {
            terms.AssetIds = ["boiler", "pump"];
            terms.Schedules =
            [
                new AgreementSchedule { Id = "pump", Name = "Pump check", TypeId = setup.TypeId, Rule = "FREQ=YEARLY", LeadDays = 0, AssetIds = ["pump"] },
                new AgreementSchedule { Id = "all", Name = "Full service", TypeId = setup.TypeId, Rule = "FREQ=YEARLY", LeadDays = 0 },
            ];
            agreement.StartDate = new DateOnly(2026, 11, 2);
        }));

        await setup.Harness.RunAsync(services => services.GetRequiredService<ServiceAgreementScheduler>().RunAsync());

        var assets = await setup.Harness.RunAsync(async services => (await services.GetRequiredService<WorkOrderStore>().GetAllAsync())
            .ToDictionary(item => item.Summary.Split(' ')[0], item => item.AssetIds.ToArray()), commit: false);

        Assert.Equal(["pump"], assets["Pump"]);
        Assert.Equal(["boiler", "pump"], assets["Full"]);
    }

    [Fact]
    public async Task TheBillableLaborOfTheAgreementsCompletedWorkOrders_CountsAgainstItsHours()
    {
        // Arrange (a 10-hour block; a completed work order with 1.5 hours of billable labor and half an hour that isn't)
        await using var setup = await SetupAsync();
        var agreementId = await setup.Harness.RunAsync(services => CreateAgreementAsync(services, setup.TypeId, (agreement, _) =>
        {
            agreement.AccountId = "contoso";
            agreement.Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 10 };
        }));
        await setup.Harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            await session.SaveAsync(new WorkOrder
            {
                ItemId = UniqueId.GenerateId(),
                Number = "WO-1",
                Summary = "Boiler repair",
                AccountId = "contoso",
                AgreementId = agreementId,
                Status = WorkOrderStatus.Completed,
                CompletedUtc = setup.Now.AddHours(-2),
                Lines =
                [
                    new WorkOrderLine { Kind = WorkOrderLineKind.Labor, QuantityUsed = 1.5m, Billable = true },
                    new WorkOrderLine { Kind = WorkOrderLineKind.Labor, QuantityUsed = 0.5m, Billable = false },
                    new WorkOrderLine { Kind = WorkOrderLineKind.Product, QuantityUsed = 3, Billable = true },
                ],
            }, false, WorkOrdersConstants.CollectionName);

            return true;
        });

        // Act
        var balance = await setup.Harness.RunAsync(async services =>
        {
            var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId);

            return await services.GetRequiredService<IAgreementBalanceService>().GetBalanceAsync(agreement);
        }, commit: false);

        // Assert
        Assert.Equal(90, balance.UsedMinutes);
        var entry = Assert.Single(balance.Entries);
        Assert.Equal("WO-1 Boiler repair", entry.Usage.Description);
    }

    [Fact]
    public async Task TheServiceAgreementsWorkOrdersKept_MoveToTheAgreementsModule_WithTheirIdsNumbersAndTerms()
    {
        // Arrange (an agreement stored as Work Orders kept it)
        await using var setup = await SetupAsync(legacy: true);
        await setup.Harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            session.Store.TypeNames[typeof(LegacyServiceAgreement)] = ServiceAgreementUpgrade.StoredTypeName;
            await session.SaveAsync(new LegacyServiceAgreement
            {
                ItemId = "4legacyagreement0000000001",
                Number = "SA-00007",
                Name = "Furnace care",
                Status = "Active",
                AccountId = "contoso",
                CustomerId = "customer-1",
                Contact = new WorkOrderContact { Name = "Pat" },
                StartDate = new DateOnly(2026, 1, 1),
                TimeZoneId = "America/New_York",
                Pricing = AgreementPricing.PerVisit,
                PricePerVisit = 120,
                Currency = "usd",
                Schedules = [new AgreementSchedule { Id = "yearly", TypeId = setup.TypeId, Rule = "FREQ=YEARLY", LeadDays = 14 }],
            }, false, WorkOrdersConstants.CollectionName);

            return true;
        });

        // Act
        var first = await setup.Harness.RunAsync(services => services.GetRequiredService<ServiceAgreementUpgrade>().RunAsync());
        var again = await setup.Harness.RunAsync(services => services.GetRequiredService<ServiceAgreementUpgrade>().RunAsync());
        var moved = await setup.Harness.RunAsync(async services => await services.GetRequiredService<IAgreementManager>().FindByIdAsync("4legacyagreement0000000001"), commit: false);

        // Assert
        Assert.Equal((1, 1, 0), first);
        Assert.Equal((0, 1, 0), again);
        Assert.Equal("SA-00007", moved.Number);
        Assert.Equal(AgreementStatus.Active, moved.Status);
        Assert.Equal("contoso", moved.AccountId);
        Assert.True(moved.TryGet<WorkOrderAgreementTerms>(out var terms));
        Assert.Equal("customer-1", terms.CustomerId);
        Assert.Equal("Pat", terms.Contact.Name);
        Assert.Equal((120m, "USD"), (terms.PricePerVisit, moved.Currency));
        Assert.Equal("yearly", Assert.Single(terms.Schedules).Id);
    }

    // The site is in New York; an agreement the site has already is in Paris.
    [Theory]
    [InlineData(false, false, null, "America/New_York")]
    [InlineData(false, true, null, null)]
    [InlineData(false, true, "Asia/Tokyo", "Asia/Tokyo")]
    [InlineData(true, false, null, "Europe/Paris")]
    [InlineData(true, true, null, null)]
    [InlineData(true, true, "Asia/Tokyo", "Asia/Tokyo")]
    public async Task AnOlderRecipe_SetsTheTimeZone_OnlyWhenItNamesOne(bool isKnown, bool namesOne, string timeZoneId, string expected)
    {
        // Arrange
        await using var setup = await SetupAsync();
        var id = isKnown
            ? await setup.Harness.RunAsync(services => CreateAgreementAsync(services, setup.TypeId, (agreement, _) => agreement.TimeZoneId = "Europe/Paris"))
            : "4recipeagreement0000000001";
        var node = new JsonObject { ["ItemId"] = id, ["Name"] = "Furnace care", ["StartDate"] = "2026-10-01" };

        if (namesOne)
        {
            node["TimeZoneId"] = timeZoneId;
        }

        // Act
        var converted = await setup.Harness.RunAsync(services => services.GetRequiredService<ServiceAgreementUpgrade>().FromRecipeAsync(node, TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.Equal((!isKnown, expected), (converted.Value.IsNew, converted.Value.Agreement.TimeZoneId));
    }

    // 'Edit' and 'Make due work orders now' need 'Manage agreements', so a viewer isn't offered them.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheAgreementPage_SaysWhetherThePersonMayChangeIt(bool manages)
    {
        // Arrange
        await using var setup = await SetupAsync();
        var id = await setup.Harness.RunAsync(services => CreateAgreementAsync(services, setup.TypeId, (_, _) => { }));
        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                manages || requirements.OfType<PermissionRequirement>().All(requirement => requirement.Permission.Name == AgreementsPermissions.ViewAgreements.Name)
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        // Act
        var result = await setup.Harness.RunAsync(async services =>
        {
            var requestServices = new ServiceCollection()
                .AddSingleton(new WorkOrderCustomers(Mock.Of<IPartyDirectory>(), services.GetRequiredService<ISession>(), []))
                .BuildServiceProvider();
            var controller = new ServiceAgreementsController(
                authorization.Object,
                services.GetRequiredService<IAgreementManager>(),
                services.GetRequiredService<ServiceAgreementScheduler>(),
                services.GetRequiredService<WorkOrderSettingManager<WorkOrderType>>(),
                new WorkOrderLookups([]),
                services.GetRequiredService<ISession>(),
                services.GetRequiredService<IClock>(),
                Mock.Of<INotifier>(),
                Mock.Of<IHtmlLocalizer<ServiceAgreementsController>>(),
                new StringLocalizer<ServiceAgreementsController>(new SourceTextLocalizerFactory()))
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(), RequestServices = requestServices } },
                TempData = Mock.Of<ITempDataDictionary>(),
            };

            return await controller.Details(id);
        }, commit: false);

        // Assert
        var model = Assert.IsType<ServiceAgreementDetailsViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.Equal(manages, model.CanManage);
    }

    [Fact]
    public void TheMigrationsSteps_AreInstanceMethods_AsOrchardCoreFindsThem()
    {
        var steps = typeof(CrestApps.OrchardCore.WorkOrders.Migrations.ServiceAgreementsMigrations)
            .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(method => method.Name.StartsWith("Create", StringComparison.Ordinal) || method.Name.StartsWith("UpdateFrom", StringComparison.Ordinal))
            .ToList();

        Assert.Equal(["CreateAsync", "UpdateFrom1Async", "UpdateFrom2Async"], steps.Select(method => method.Name).Order());
        Assert.All(steps, method => Assert.False(method.IsStatic, method.Name + " is static."));
    }

    private static async Task<string> CreateAgreementAsync(IServiceProvider services, string typeId, Action<Agreement, WorkOrderAgreementTerms> configure)
    {
        var manager = services.GetRequiredService<IAgreementManager>();
        var agreement = await manager.NewAsync();
        var terms = new WorkOrderAgreementTerms { CustomerId = "customer-1", Contact = new WorkOrderContact { Name = "Pat" } };

        agreement.Name = "Furnace care";
        agreement.Status = AgreementStatus.Active;
        agreement.StartDate = new DateOnly(2026, 10, 1);
        agreement.TimeZoneId = "America/New_York";
        configure(agreement, terms);
        agreement.Put(terms);

        var validation = await manager.ValidateAsync(agreement);
        Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
        await manager.CreateAsync(agreement);

        return agreement.ItemId;
    }

    private static Task<bool> CompleteAsync(Setup setup, string id)
        => setup.Harness.RunAsync(async services =>
        {
            var service = services.GetRequiredService<WorkOrderService>();
            Assert.Empty((await service.ChangeStatusAsync(id, WorkOrderStatus.InProgress, null, null, "tech")).Errors);
            Assert.Empty((await service.CompleteAsync(id, "tech")).Errors);

            return true;
        });

    private static async Task<Setup> SetupAsync(bool legacy = false)
    {
        var setup = new Setup();
        var clock = new Mock<IClock>();
        var billing = new Mock<IWorkOrderBilling> { CallBase = true };

        clock.SetupGet(c => c.UtcNow).Returns(() => setup.Now);
        billing
            .Setup(value => value.InvoiceAsync(It.IsAny<WorkOrder>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((WorkOrder _, decimal amount, string currency, CancellationToken _) =>
            {
                setup.Billed.Add((amount, currency));

                return "transaction-1";
            });

        setup.Harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddSingleton(clock.Object);
                services.AddSingleton(billing.Object);
                services.AddWorkOrdersWithServiceLevels();
                services.AddServiceAgreementsCore();
                services.AddScoped<ICatalogEntryHandler<Agreement>, AgreementHandler>();
                services.AddSingleton<INumberSequence, InMemoryNumberSequence>();
            },
            async builder =>
            {
                await WorkOrderTestStores.CreateSchemaAsync(builder);
                await AgreementsIndexSchema.CreateAsync(builder);

                if (legacy)
                {
                    await builder.CreateMapIndexTableAsync<ServiceAgreementIndex>(table => table.Column<string>("ItemId", column => column.WithLength(26)), collection: WorkOrdersConstants.CollectionName);
                }
            },
            [.. WorkOrderTestStores.IndexProviders, new AgreementIndexProvider(), .. legacy ? new IIndexProvider[] { new LegacyServiceAgreementIndexProvider() } : []],
            [.. WorkOrderTestStores.Collections, AgreementsConstants.CollectionName]);

        setup.TypeId = await setup.Harness.RunAsync(async services =>
        {
            var types = services.GetRequiredService<WorkOrderSettingManager<WorkOrderType>>();
            var type = await types.NewAsync();

            type.Name = "Furnace service";
            type.BillingMode = WorkOrderBillingMode.FixedPrice;
            type.FixedPrice = 150;
            await types.CreateAsync(type);

            return type.ItemId;
        });

        return setup;
    }

    // Writes the index row Work Orders wrote for its own agreements.
    private sealed class LegacyServiceAgreementIndexProvider : IndexProvider<LegacyServiceAgreement>
    {
        public LegacyServiceAgreementIndexProvider()
        {
            CollectionName = WorkOrdersConstants.CollectionName;
        }

        public override void Describe(DescribeContext<LegacyServiceAgreement> context)
            => context.For<ServiceAgreementIndex>().Map(item => new ServiceAgreementIndex { ItemId = item.ItemId });
    }

    private sealed class Setup : IAsyncDisposable
    {
        public CalendarTestHarness Harness { get; set; }

        public string TypeId { get; set; }

        public List<(decimal Amount, string Currency)> Billed { get; } = [];

        public DateTime Now { get; set; } = CalendarTestHarness.Now;

        public ValueTask DisposeAsync() => Harness?.DisposeAsync() ?? ValueTask.CompletedTask;
    }
}
