using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Benchmarks.Psa.ReferenceData;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.Reports.Services;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.DataSources;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using YesSql;

namespace CrestApps.OrchardCore.Psa.IntegrationTests.Performance;

/// <summary>
/// The load and soak run of WP16-T04: a PSA tenant on SQLite is filled with a scaled copy of the reference data set
/// (<see cref="PsaReferenceDataGenerator"/>), then the budgets of plan section 23 that a single machine can measure are
/// timed and compared with their p95 budget. The numbers are written to the test output; record them in
/// <c>docs/engineering/psa/performance.md</c>.
/// </summary>
/// <remarks>
/// The run is heavy, so it only runs when asked: set <c>PSA_LOAD_TESTS=true</c> (and optionally <c>PSA_LOAD_SCALE</c>,
/// the share of the reference data set, default 0.01) and filter on the trait, for example
/// <c>dotnet CrestApps.OrchardCore.Psa.IntegrationTests.dll -trait "Category=Load"</c>. Without the variable each test is
/// skipped, so the normal test run and CI stay fast.
/// </remarks>
[Collection(PsaCollection.Name)]
[Trait("Category", "Load")]
public sealed class PsaLoadTests
{
    private const int Samples = 20;

    // The Remote support stage of the Psa recipe.
    private const string RemoteSupport = "y9n478s3xgs0wf68van69ecj8q";

    private static readonly SemaphoreSlim _seedLock = new(1, 1);
    private static Seeded _seeded;

    private readonly PsaTestHost _host;

    public PsaLoadTests(PsaTestHost host)
    {
        _host = host;
    }

    private static bool Enabled
        => string.Equals(Environment.GetEnvironmentVariable("PSA_LOAD_TESTS"), "true", StringComparison.OrdinalIgnoreCase);

    private static double Scale
        => double.TryParse(Environment.GetEnvironmentVariable("PSA_LOAD_SCALE"), NumberStyles.Float, CultureInfo.InvariantCulture, out var scale) && scale > 0 ? scale : 0.01;

    [Fact]
    public async Task AdminPages_WithinTheirBudget()
    {
        Assert.SkipUnless(Enabled, "Set PSA_LOAD_TESTS=true to run the load tests.");

        // Arrange
        var seeded = await SeedAsync();
        var pages = new (string Name, string Path, double BudgetMs)[]
        {
            ("Ticket list", "Admin/tickets", 800),
            ("Ticket list, second page", "Admin/tickets?page=2", 800),
            ("Account list", "Admin/Contents/ContentItems/Account", 800),
            ("Agreement list", "Admin/agreements", 800),
            ("Invoice list", "Admin/invoices", 800),
            ("Project list", "Admin/projects", 800),
            ("Time approvals list", "Admin/time/approvals", 800),
            ("Billing review", "Admin/commerce/billing-review", 800),
            ("Resource planning board", "Admin/resource-planning", 1500),
            ("Allocation board", "Admin/resource-planning/allocations", 800),
            ("Dispatch board (no visits: the reference set has none)", "Admin/dispatch/board", 1500),
            ("Admin dashboard (KPI tiles)", "Admin", 800),
            ("Ticket page", $"Admin/ticket/{seeded.TicketId}", 600),
        };

        // Act
        var results = new List<Measurement>();

        foreach (var (name, path, budget) in pages)
        {
            results.Add(await MeasurePageAsync(seeded.Tenant, name, path, budget));
        }

        // Assert
        Report(seeded, results);
        Assert.All(results, result => Assert.True(result.Status == HttpStatusCode.OK, $"{result.Name} answered {result.Status}."));
        Assert.Empty(results.Where(result => !result.WithinBudget).Select(result => result.ToString()));
    }

    [Fact]
    public async Task CoverageResolution_WithinTwentyMilliseconds()
    {
        Assert.SkipUnless(Enabled, "Set PSA_LOAD_TESTS=true to run the load tests.");

        // Arrange
        var seeded = await SeedAsync();
        var generator = PsaReferenceDataGenerator.Create(Scale);
        var timings = new List<double>();

        // Act: resolve the coverage of the time entries of the data set, one scope as a posting run uses.
        await _host.InTenantAsync(seeded.Tenant, async services =>
        {
            var coverage = services.GetRequiredService<IAgreementCoverageService>();

            foreach (var entry in generator.TimeEntries().Take(Samples * 10))
            {
                var watch = Stopwatch.StartNew();
                var decision = await coverage.ResolveAsync(new CoverageRequest
                {
                    AccountId = entry.AccountId,
                    WorkDate = DateOnly.FromDateTime(entry.StartUtc),
                    WorkStartUtc = entry.StartUtc,
                    TimeStageId = RemoteSupport,
                }, TestContext.Current.CancellationToken);

                watch.Stop();
                timings.Add(watch.Elapsed.TotalMilliseconds);
                Assert.Null(decision.Error);
            }
        });

        // Assert
        var result = Measurement.Of("Coverage resolution", timings.Skip(5).ToList(), 20);

        Report(seeded, [result]);
        Assert.True(result.WithinBudget, result.ToString());
    }

    [Fact]
    public async Task ApprovingASixtyEntryPeriod_WithinThreeSeconds()
    {
        Assert.SkipUnless(Enabled, "Set PSA_LOAD_TESTS=true to run the load tests.");

        // Arrange: a technician's week of 60 entries on tickets of one account, charged to its agreement.
        var seeded = await SeedAsync();
        var (userId, day) = await _host.InTenantAsync(seeded.Tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var user = new User { UserName = "load-tech", Email = "load-tech@example.com", EmailConfirmed = true, RoleNames = ["Administrator"] };
            var created = await users.CreateAsync(user, PsaTestHost.AdminPassword);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            var now = services.GetRequiredService<IClock>().UtcNow;
            var monday = now.Date.AddDays(-7 - (((int)now.DayOfWeek + 6) % 7));
            var tracker = services.GetRequiredService<ITimeTrackerService>();

            for (var index = 0; index < 60; index++)
            {
                var start = DateTime.SpecifyKind(monday.AddDays(index / 12).AddHours(8).AddMinutes(index % 12 * 40), DateTimeKind.Utc);
                var added = await tracker.AddAsync(new TimeEntry
                {
                    UserId = user.UserId,
                    UserName = user.UserName,
                    StageId = RemoteSupport,
                    StartUtc = start,
                    EndUtc = start.AddMinutes(30),
                    Source = TimeTrackerConstants.Sources.Ticket,
                    SourceRef = "Ticket:" + seeded.TicketId,
                    ChargedTo = new RecordRef(AgreementsConstants.RecordKind, seeded.AgreementId),
                }, "admin", "Load test work.", TestContext.Current.CancellationToken);

                Assert.True(added.Succeeded, string.Join(" ", added.Errors));
            }

            return (user.UserId, DateOnly.FromDateTime(monday));
        });

        // Act
        var submit = Stopwatch.StartNew();
        var submitted = await _host.InTenantAsync(seeded.Tenant, services => services.GetRequiredService<ITimeApprovalService>().SubmitAsync(userId, day, null, TestContext.Current.CancellationToken));
        submit.Stop();

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        var approve = Stopwatch.StartNew();
        var approved = await _host.InTenantAsync(seeded.Tenant, services => services.GetRequiredService<ITimeApprovalService>().ApproveAsync(submitted.Approval.ItemId, "manager", null, TestContext.Current.CancellationToken));
        approve.Stop();

        // Assert
        var results = new[]
        {
            Measurement.Of("Submitting a 60-entry period", [submit.Elapsed.TotalMilliseconds], 3000),
            Measurement.Of("Approving a 60-entry period", [approve.Elapsed.TotalMilliseconds], 3000),
        };

        Report(seeded, results);
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.Empty(results.Where(result => !result.WithinBudget).Select(result => result.ToString()));
    }

    [Fact]
    public async Task PostingTenThousandBillableItems_WithinTenMinutes()
    {
        Assert.SkipUnless(Enabled, "Set PSA_LOAD_TESTS=true to run the load tests.");

        // Arrange: 10,000 approved billable items over the accounts of the data set.
        var seeded = await SeedAsync();
        var generator = PsaReferenceDataGenerator.Create(Scale);
        var accounts = generator.Accounts().Select(account => new PartyRef(PartyKinds.Account, account.Id)).ToArray();
        var ids = new List<string>();

        for (var batch = 0; batch < 10_000 / 500; batch++)
        {
            ids.AddRange(await _host.InTenantAsync(seeded.Tenant, async services =>
            {
                var manager = services.GetRequiredService<IBillableItemManager>();
                var made = new List<string>();

                for (var index = batch * 500; index < (batch + 1) * 500; index++)
                {
                    var item = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

                    item.Party = accounts[index % accounts.Length];
                    item.PartyName = item.Party.Id;
                    item.Kind = DocumentLineKind.Time;
                    item.Date = new DateOnly(2026, 11, 2).AddDays(index % 20);
                    item.Description = $"Load work {index}";
                    item.Quantity = 0.5m;
                    item.UnitCost = 120m;
                    item.Currency = "USD";
                    await manager.CreateAsync(item, TestContext.Current.CancellationToken);
                    made.Add(item.ItemId);
                }

                return made;
            }));
        }

        foreach (var chunk in ids.Chunk(1000))
        {
            var approved = await _host.InTenantAsync(seeded.Tenant, services => services.GetRequiredService<IBillingReviewService>().ApproveAsync(chunk, new BillingReviewer("reviewer", "Reviewer"), TestContext.Current.CancellationToken));

            Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        }

        // Act
        var watch = Stopwatch.StartNew();
        var posted = await _host.InTenantAsync(seeded.Tenant, services => services.GetRequiredService<IBillingReviewService>().PostAsync(new BillingPostRequest { CutOffDate = new DateOnly(2026, 11, 30) }, TestContext.Current.CancellationToken));
        watch.Stop();

        // Assert
        var result = Measurement.Of("Posting 10,000 billable items", [watch.Elapsed.TotalMilliseconds], 600_000);

        Report(seeded, [result]);
        Assert.True(posted.Succeeded, string.Join(" ", posted.Errors));
        Assert.Equal(ids.Count, posted.PostedItemIds.Count);
        Assert.True(result.WithinBudget, result.ToString());
    }

    [Fact]
    public async Task DataSets_Measured()
    {
        Assert.SkipUnless(Enabled, "Set PSA_LOAD_TESTS=true to run the load tests.");

        // Arrange: the data sets the PSA KPIs and the report builder read, by data source.
        var seeded = await SeedAsync();
        var dataSets = new (string Source, string DataSet)[]
        {
            ("Tickets", "Tickets"),
            ("Tickets", "TicketServiceLevelAttainment"),
            ("TimeApproval", "TimeEntries"),
            ("TimeApproval", "TimeApprovalCompliance"),
            ("Agreements", "AgreementRegister"),
            ("Agreements", "AgreementBalances"),
            ("Agreements", "AgreementRecurringLines"),
            ("Invoicing", "BillingReviewItems"),
            ("Invoicing", "Invoices"),
            ("Projects", "Projects"),
            ("Projects", "ProjectTasks"),
            ("ResourcePlanning", "CapacityDays"),
        };
        var results = new List<Measurement>();

        // Act: every row of each data set, as the administrator, as the KPIs read them.
        await _host.InTenantAsync(seeded.Tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(PsaTestHost.AdminUserName);
            var admin = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
            var manager = services.GetRequiredService<IDataSourceManager>();

            foreach (var (source, dataSet) in dataSets)
            {
                if (manager.GetDataSource(source) is not { } dataSource)
                {
                    continue;
                }

                var timings = new List<double>();
                var rows = 0;

                for (var sample = 0; sample < 4; sample++)
                {
                    var watch = Stopwatch.StartNew();
                    var table = await dataSource.ReadRowsAsync(new DataSourceQuery
                    {
                        DataSet = dataSet,
                        Fields = new HashSet<string>(StringComparer.Ordinal),
                        MaxRows = 200_000,
                        Context = new DataSourceContext { User = admin },
                    }, 200_000, TestContext.Current.CancellationToken);
                    watch.Stop();
                    timings.Add(watch.Elapsed.TotalMilliseconds);
                    rows = table.Rows.Count;
                }

                results.Add(Measurement.Of($"Data set {source}/{dataSet} ({rows} rows)", timings.Skip(1).ToList(), 800));
            }
        });

        // Assert
        Report(seeded, results);
        // The plan sets no budget for these; they are measured against the list budget and reported, not asserted (see
        // docs/engineering/psa/performance.md). A failure here means the run itself broke.
        Assert.NotEmpty(results);
    }

    [Fact]
    public async Task KpiReports_Measured()
    {
        Assert.SkipUnless(Enabled, "Set PSA_LOAD_TESTS=true to run the load tests.");

        // Arrange
        var seeded = await SeedAsync();
        var results = new List<Measurement>();

        // Act: the KPI reports computed from the tickets and time of the data set, as the report page runs them.
        await _host.InTenantAsync(seeded.Tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(PsaTestHost.AdminUserName);
            var admin = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
            var reports = services.GetRequiredService<IReportManager>();

            foreach (var name in new[] { "psa-kpis", "psa-financial-kpis" })
            {
                var timings = new List<double>();

                for (var sample = 0; sample < 6; sample++)
                {
                    var watch = Stopwatch.StartNew();
                    await reports.GetReport(name).RunAsync(new ReportContext(new ReportFilter { ReportName = name }) { User = admin }, TestContext.Current.CancellationToken);
                    watch.Stop();
                    timings.Add(watch.Elapsed.TotalMilliseconds);
                }

                results.Add(Measurement.Of($"KPI report {name}", timings.Skip(1).ToList(), 800));
            }
        });

        // Assert
        Report(seeded, results);
        // The plan sets no budget for these; they are measured against the list budget and reported, not asserted (see
        // docs/engineering/psa/performance.md). A failure here means the run itself broke.
        Assert.NotEmpty(results);
    }

    // Fills one tenant for the whole run: accounts, tickets and time entries of the scaled reference data set, and an
    // agreement for every account.
    private async Task<Seeded> SeedAsync()
    {
        await _seedLock.WaitAsync(TestContext.Current.CancellationToken);

        try
        {
            if (_seeded is not null)
            {
                return _seeded;
            }

            var generator = PsaReferenceDataGenerator.Create(Scale);
            var tenant = await _host.CreateTenantAsync(global::CrestApps.OrchardCore.Agreements.Invoicing.AgreementInvoicingConstants.Features.Area, TimeTrackerConstants.Features.Approvals, global::CrestApps.OrchardCore.Dispatch.DispatchConstants.Features.Dispatch);
            var watch = Stopwatch.StartNew();

            // The load run measures pages, not the session policy, so its idle and absolute limits are turned off.
            await _host.InTenantAsync(tenant, async services =>
            {
                var features = services.GetRequiredService<IShellFeaturesManager>();
                var sessionPolicy = (await features.GetEnabledFeaturesAsync()).Where(feature => feature.Id == UsersConstants.Feature.SessionPolicy).ToList();

                if (sessionPolicy.Count > 0)
                {
                    await features.DisableFeaturesAsync(sessionPolicy, force: true);
                }
            });

            var adminId = await _host.InTenantAsync(tenant, async services => ((User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(PsaTestHost.AdminUserName)).UserId);

            foreach (var accounts in generator.Accounts().Chunk(250))
            {
                await _host.InTenantAsync(tenant, async services =>
                {
                    var contentManager = services.GetRequiredService<IContentManager>();
                    var agreements = services.GetRequiredService<IAgreementManager>();

                    foreach (var generated in accounts)
                    {
                        var account = await contentManager.NewAsync("Account");

                        account.ContentItemId = generated.Id;
                        account.DisplayText = generated.Name;
                        account.Alter<global::OrchardCore.Title.Models.TitlePart>("TitlePart", part => part.Title = generated.Name);
                        await contentManager.CreateAsync(account, VersionOptions.Published);

                        var agreement = await agreements.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

                        agreement.Name = "Managed services";
                        agreement.AccountId = generated.Id;
                        agreement.Kind = AgreementKinds.RecurringService;
                        agreement.Currency = "USD";
                        agreement.TimeZoneId = "UTC";
                        agreement.Status = AgreementStatus.Active;
                        agreement.StartDate = new DateOnly(2024, 1, 1);
                        agreement.Entitlements = [new AgreementEntitlement { Id = "hours", Name = "Remote support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
                        await agreements.CreateAsync(agreement, TestContext.Current.CancellationToken);
                    }
                });
            }

            var (deskId, statuses, priorities) = await _host.InTenantAsync(tenant, async services =>
            {
                var desk = (await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(TestContext.Current.CancellationToken)).First();
                var statusList = (await services.GetRequiredService<ICatalog<TicketStatus>>().GetAllAsync(TestContext.Current.CancellationToken)).OrderBy(status => status.Order).ToList();
                var priorityList = (await services.GetRequiredService<ICatalog<TicketPriority>>().GetAllAsync(TestContext.Current.CancellationToken)).OrderBy(priority => priority.Rank).ToList();

                return (desk.ItemId, statusList, priorityList);
            });

            string ticketId = null;

            foreach (var tickets in generator.Tickets().Chunk(250))
            {
                var first = await _host.InTenantAsync(tenant, async services =>
                {
                    var contentManager = services.GetRequiredService<IContentManager>();
                    string firstId = null;

                    foreach (var generated in tickets)
                    {
                        var ticket = await contentManager.NewAsync("Incident");
                        var status = StatusOf(statuses, generated.Status);
                        var priority = priorities[Math.Min(priorities.Count - 1, Math.Max(0, PsaReferenceVocabulary.TicketPriorities.ToList().IndexOf(generated.Priority)))];

                        ticket.DisplayText = generated.Title;
                        ticket.Alter<TicketPart>(part =>
                        {
                            part.Number = generated.Number.ToString(CultureInfo.InvariantCulture);
                            part.DeskId = deskId;
                            part.StatusId = status.ItemId;
                            part.StatusCategory = status.Category;
                            part.PriorityId = priority.ItemId;
                            part.PriorityRank = priority.Rank;
                            part.AccountId = generated.AccountId;
                            part.Channel = TicketsConstants.Channels.Import;
                            part.ClosedUtc = generated.ClosedUtc;
                        });
                        ticket.CreatedUtc = generated.CreatedUtc;
                        await contentManager.CreateAsync(ticket, VersionOptions.Published);
                        firstId ??= ticket.ContentItemId;
                    }

                    return firstId;
                });

                ticketId ??= first;
            }

            foreach (var entries in generator.TimeEntries().Chunk(1000))
            {
                await _host.InTenantAsync(tenant, async services =>
                {
                    var store = services.GetRequiredService<TimeEntryStore>();

                    foreach (var generated in entries)
                    {
                        await store.CreateAsync(new TimeEntry
                        {
                            ItemId = global::CrestApps.Core.UniqueId.GenerateId(),
                            UserId = adminId,
                            UserName = PsaTestHost.AdminUserName,
                            StageId = RemoteSupport,
                            StartUtc = generated.StartUtc,
                            EndUtc = generated.StartUtc.AddMinutes(generated.Minutes),
                            Source = TimeTrackerConstants.Sources.Import,
                            SourceRef = $"{generated.SubjectKind}:{generated.SubjectId}",
                            CreatedUtc = generated.StartUtc,
                        }, TestContext.Current.CancellationToken);
                    }
                });
            }

            var agreementId = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<AgreementStore>().GetAllAsync(TestContext.Current.CancellationToken)).First().ItemId);

            watch.Stop();
            _seeded = new Seeded(tenant, generator.Size, ticketId, agreementId, watch.Elapsed);

            return _seeded;
        }
        finally
        {
            _seedLock.Release();
        }
    }

    private static TicketStatus StatusOf(List<TicketStatus> statuses, string name)
    {
        var category = name switch
        {
            "New" => TicketStatusCategory.New,
            "Waiting" => TicketStatusCategory.Pending,
            "Resolved" => TicketStatusCategory.Solved,
            "Closed" => TicketStatusCategory.Closed,
            _ => TicketStatusCategory.Open,
        };

        return statuses.FirstOrDefault(status => status.Category == category) ?? statuses[0];
    }

    private async Task<Measurement> MeasurePageAsync(PsaTenant tenant, string name, string path, double budgetMs)
    {
        var settings = _host.GetSettings(tenant.Name);
        var cookies = await _host.InTenantAsync(tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(PsaTestHost.AdminUserName);
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
            var options = services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
            var now = DateTimeOffset.UtcNow;
            var value = options.TicketDataFormat.Protect(new AuthenticationTicket(principal, new AuthenticationProperties { IssuedUtc = now, ExpiresUtc = now.AddHours(1) }, IdentityConstants.ApplicationScheme));
            var context = new DefaultHttpContext();

            options.CookieManager.AppendResponseCookie(context, options.Cookie.Name, value, new CookieOptions());

            return context.Response.Headers.SetCookie.Select(header => header.Split(';', 2)[0]).ToList();
        });

        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { BaseAddress = _host.BaseAddress, Timeout = TimeSpan.FromMinutes(2) };
        var timings = new List<double>();
        var status = HttpStatusCode.OK;

        // Two warm-up requests compile the views and fill the caches; the samples after them are timed.
        for (var sample = 0; sample < Samples + 2; sample++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{settings.RequestUrlPrefix}/{path}");

            request.Headers.Add("Cookie", string.Join("; ", cookies));

            var watch = Stopwatch.StartNew();
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
            watch.Stop();

            if (response.StatusCode != HttpStatusCode.OK)
            {
                status = response.StatusCode;
            }

            if (sample >= 2)
            {
                timings.Add(watch.Elapsed.TotalMilliseconds);
            }
        }

        return Measurement.Of(name, timings, budgetMs) with { Status = status };
    }

    private static void Report(Seeded seeded, IEnumerable<Measurement> results)
    {
        var output = TestContext.Current.TestOutputHelper;

        output?.WriteLine($"Data set at scale {Scale.ToString(CultureInfo.InvariantCulture)}: {seeded.Size.Accounts} accounts, {seeded.Size.Tickets} tickets, {seeded.Size.TimeEntries} time entries; seeded in {seeded.SeedTime.TotalSeconds:F0} s.");

        foreach (var result in results)
        {
            output?.WriteLine(result.ToString());
        }
    }

    private sealed record Seeded(PsaTenant Tenant, PsaReferenceDataSize Size, string TicketId, string AgreementId, TimeSpan SeedTime);

    private sealed record Measurement(string Name, double P50, double P95, double Max, int Count, double BudgetMs)
    {
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;

        public bool WithinBudget => P95 <= BudgetMs;

        public static Measurement Of(string name, IReadOnlyList<double> timings, double budgetMs)
        {
            var sorted = timings.Order().ToArray();

            return new Measurement(name, Percentile(sorted, 0.50), Percentile(sorted, 0.95), sorted[^1], sorted.Length, budgetMs);
        }

        public override string ToString()
            => string.Create(CultureInfo.InvariantCulture, $"{Name}: p50 {P50:F1} ms, p95 {P95:F1} ms, max {Max:F1} ms over {Count} samples; budget {BudgetMs:F0} ms; {(WithinBudget ? "within" : "OVER")}");

        private static double Percentile(double[] sorted, double share)
            => sorted[Math.Clamp((int)Math.Ceiling(share * sorted.Length) - 1, 0, sorted.Length - 1)];
    }
}
