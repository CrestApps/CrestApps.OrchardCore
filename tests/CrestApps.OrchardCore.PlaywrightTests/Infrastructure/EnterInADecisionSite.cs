using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Marketing;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Scheduling;
using CrestApps.OrchardCore.Scheduling.Core.Services;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.PlaywrightTests.Infrastructure;

/// <summary>
/// A tenant with an appointment, an event with an invitation and a campaign, whose pages pressed another button than the
/// one meant when somebody pressed Enter in a field, and with a decided request of each kind whose note has several lines.
/// </summary>
public sealed class EnterInADecisionSite : IAsyncLifetime
{
    /// <summary>
    /// A note of two lines, as a browser posts it.
    /// </summary>
    public const string NoteOfTwoLines = "Not in the week of the stock count.\r\nAsk again for March.";

    private const string FrontTheme = "CrestApps.OrchardCore.CrestAppsTheme";
    private const string SenderAddress = "news@example.com";
    private const string TimeZoneId = "America/New_York";

    private readonly SiteFixture _site;

    private TestTenant _tenant;
    private int _added;

    /// <summary>
    /// Initializes a new instance of the <see cref="EnterInADecisionSite"/> class.
    /// </summary>
    /// <param name="site">The shared fixture, for its host and its browser.</param>
    public EnterInADecisionSite(SiteFixture site)
    {
        _site = site;
    }

    /// <summary>
    /// Gets the address of the tenant, or <see langword="null"/> when the tests drive a running site.
    /// </summary>
    public Uri BaseAddress => _tenant?.BaseAddress;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        if (_site.Host is null)
        {
            return;
        }

        _tenant = await _site.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            SchedulingConstants.Features.Scheduling,
            CalendarsConstants.Features.Calendars,
            MarketingConstants.Feature,
            WorkforceConstants.Features.TimeOff,
            WorkforceConstants.Features.Portal,
            ApprovalsConstants.Features.Approvals,
            PayrollConstants.Features.Payroll,
            "OrchardCore.Email.Smtp",
            FrontTheme);

        // The mail goes into a folder, so nothing leaves the test.
        var mail = Directory.CreateDirectory(Path.Combine(_site.Host.ContentRootPath, "mail"));

        await _site.Host.RunRecipeAsync(_tenant.Name, new JsonObject
        {
            ["name"] = "EnterInADecision",
            ["steps"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "Settings",
                    ["BaseUrl"] = "https://store.example.com",
                    ["EmailSettings"] = new JsonObject { ["DefaultProviderName"] = "SMTP" },
                    ["SmtpSettings"] = new JsonObject { ["IsEnabled"] = true, ["DefaultSender"] = SenderAddress, ["Host"] = "localhost", ["DeliveryMethod"] = "SpecifiedPickupDirectory", ["PickupDirectoryLocation"] = mail.FullName },
                },
                new JsonObject
                {
                    ["name"] = "Themes",
                    ["Site"] = FrontTheme,
                }),
        });
    }

    /// <summary>
    /// Lets customers see and change their own appointments.
    /// </summary>
    /// <returns>A task.</returns>
    public Task EnableSelfServiceAsync()
        => _site.Host.EnableFeaturesAsync(_tenant.Name, SchedulingConstants.Features.SelfService);

    /// <summary>
    /// Opens a page of the tenant without signing in. Skips the calling test when there is no browser or no hosted site.
    /// </summary>
    /// <param name="viewportName">The name of the viewport.</param>
    /// <returns>The page.</returns>
    public async Task<SitePage> OpenAsVisitorAsync(string viewportName)
    {
        if (_tenant is null)
        {
            Assert.Skip(_site.SkipReason ?? "The test sets up a tenant on the hosted site.");
        }

        return await _site.OpenAsync(_tenant.BaseAddress, Viewport.Named(viewportName));
    }

    /// <summary>
    /// Opens a page of the tenant, signed in as the administrator. Skips the calling test when there is no browser or no
    /// hosted site.
    /// </summary>
    /// <param name="viewportName">The name of the viewport.</param>
    /// <returns>The page.</returns>
    public async Task<SitePage> OpenAsync(string viewportName)
    {
        var page = await OpenAsVisitorAsync(viewportName);
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        return page;
    }

    /// <summary>
    /// Runs something with the services of the tenant.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="operation">What to run.</param>
    /// <returns>The result.</returns>
    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _site.Host.InTenantAsync(_tenant.Name, operation);

    /// <summary>
    /// Books an appointment that waits to be confirmed.
    /// </summary>
    /// <returns>Its id.</returns>
    public async Task<string> AddAppointmentAsync()
    {
        var typeId = await InTenantAsync(async services =>
        {
            var calendar = await AddCalendarAsync(services, "Front desk");
            var resource = new SchedulingResource
            {
                Name = "Front desk",
                CalendarId = calendar.ItemId,
                TimeZoneId = TimeZoneId,
                WorkingHours = [.. Enum.GetValues<DayOfWeek>().Select(day => new SchedulingWorkingHours { Day = day, Start = "09:00", End = "17:00" })],
            };
            await services.GetRequiredService<SchedulingResourceStore>().CreateAsync(resource);

            var type = new AppointmentType { Name = "Consultation", DurationMinutes = 60, SlotIntervalMinutes = 60, MinimumNoticeMinutes = 0, RequiresConfirmation = true, ResourceIds = [resource.ItemId] };
            await services.GetRequiredService<AppointmentTypeStore>().CreateAsync(type);

            return type.ItemId;
        });

        return await InTenantAsync(async services =>
        {
            var booked = await services.GetRequiredService<IAppointmentService>().BookAsync(new AppointmentRequest
            {
                AppointmentTypeId = typeId,
                StartUtc = CalendarTime.ToUtc(DateTime.UtcNow.Date.AddDays(3).AddHours(10), TimeZoneId),
                CustomerName = "Alex Rivera",
                CustomerEmail = "alex.rivera@example.com",
                Source = "Journey",
            });

            Assert.True(booked.Succeeded, string.Join(" ", booked.Errors));

            return booked.Appointment.ItemId;
        });
    }

    /// <summary>
    /// Adds an event the administrator is invited to and hasn't answered.
    /// </summary>
    /// <param name="title">Its title.</param>
    /// <param name="hour">The hour it starts.</param>
    /// <returns>Its id.</returns>
    public Task<string> AddInvitationAsync(string title = "Stock count", int hour = 9)
        => InTenantAsync(async services =>
        {
            var user = (User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(TestSiteLogin.UserName);
            var events = services.GetRequiredService<ICalendarEventManager>();
            var invitation = await events.NewAsync(await AddCalendarAsync(services, "Store calendar"));

            invitation.Title = title;
            invitation.Start = DateTime.UtcNow.Date.AddDays(3).AddHours(hour);
            invitation.End = invitation.Start.AddHours(2);
            invitation.TimeZoneId = TimeZoneId;
            invitation.Attendees = [new CalendarAttendee { UserId = user.UserId, Name = "Jordan Lee" }];

            var created = await events.CreateAsync(invitation);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Message)));

            return created.Value.ItemId;
        });

    /// <summary>
    /// Adds a draft of a campaign to every customer.
    /// </summary>
    /// <returns>Its id.</returns>
    public Task<string> AddCampaignAsync()
        => InTenantAsync(async services =>
        {
            var endpoints = services.GetRequiredService<IOmnichannelChannelEndpointManager>();

            if (await endpoints.GetByServiceAddressAsync(OmnichannelConstants.Channels.Email, SenderAddress) is null)
            {
                var endpoint = await endpoints.NewAsync();
                endpoint.DisplayText = "Store news";
                endpoint.Channel = OmnichannelConstants.Channels.Email;
                endpoint.Value = SenderAddress;
                endpoint.Capabilities = [OmnichannelConstants.Channels.Email];
                await endpoints.CreateAsync(endpoint);
            }

            var segment = new Segment { Name = "Every customer", CreatedUtc = DateTime.UtcNow };
            await services.GetRequiredService<ISegmentStore>().CreateAsync(segment);

            var campaign = new Campaign
            {
                Name = "Spring news",
                AudienceKind = CampaignAudienceKinds.Segment,
                SegmentId = segment.ItemId,
                SenderAddress = SenderAddress,
                Subject = "New for spring",
                Body = "<p>Hello, our spring range is here.</p>",
                CreatedUtc = DateTime.UtcNow,
            };
            await services.GetRequiredService<ICampaignStore>().CreateAsync(campaign);

            return campaign.ItemId;
        });

    /// <summary>
    /// Adds time off of the administrator that was declined with a note of two lines.
    /// </summary>
    /// <returns>The id of the request.</returns>
    public async Task<string> AddDeclinedTimeOffAsync()
    {
        var name = $"Reception {Interlocked.Increment(ref _added)}";
        var (workerId, typeId, policyId) = await InTenantAsync(async services =>
        {
            var teams = services.GetRequiredService<ITeamManager>();
            var team = await teams.NewAsync();
            team.Name = name;
            team.TimeZoneId = TimeZoneId;
            await teams.CreateAsync(team);

            var user = (User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(TestSiteLogin.UserName);
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var worker = await staff.FindByUserIdAsync(user.UserId);
            var isNew = worker is null;

            worker ??= await staff.NewAsync();
            worker.DisplayName = "Sam Ortiz";
            worker.UserId = user.UserId;
            worker.PrimaryTeamId = team.ItemId;
            worker.TeamMemberships = [new TeamMembership { TeamId = team.ItemId, EffectiveFrom = new DateOnly(2026, 1, 1) }];

            if (isNew)
            {
                await staff.CreateAsync(worker);
            }
            else
            {
                await staff.UpdateAsync(worker);
            }

            var types = services.GetRequiredService<ITimeOffTypeManager>();
            var type = await types.NewAsync();
            type.Name = $"Vacation {name}";
            await types.CreateAsync(type);

            var policies = services.GetRequiredService<ITimeOffPolicyManager>();
            var policy = await policies.NewAsync();
            policy.Name = type.Name;
            policy.TypeId = type.ItemId;
            policy.AccrualMethod = TimeOffAccrualMethod.None;
            policy.Assignments.Add(new TimeOffPolicyAssignment { TeamId = team.ItemId });
            await policies.CreateAsync(policy);

            return (worker.ItemId, type.ItemId, policy.ItemId);
        });

        await InTenantAsync(async services =>
        {
            var opened = await services.GetRequiredService<ITimeOffBalanceService>().AdjustAsync(new TimeOffAdjustment { WorkerId = workerId, PolicyId = policyId, Kind = TimeOffLedgerKind.Opening, Amount = 80m, EffectiveDate = new DateOnly(2026, 1, 1) }, "journey");

            Assert.True(opened.Succeeded, string.Join(" ", opened.Errors));

            return workerId;
        });

        var requestId = await InTenantAsync(async services =>
        {
            var submitted = await services.GetRequiredService<ITimeOffRequestService>().SubmitAsync(new TimeOffRequestInput { WorkerId = workerId, TypeId = typeId, StartDate = new DateOnly(2027, 2, 1), EndDate = new DateOnly(2027, 2, 3) }, "journey");

            Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

            return submitted.Value.ItemId;
        });

        return await InTenantAsync(async services =>
        {
            var declined = await services.GetRequiredService<ITimeOffRequestService>().DeclineAsync(requestId, "journey-approver", NoteOfTwoLines);

            Assert.True(declined.Succeeded, string.Join(" ", declined.Errors));

            return requestId;
        });
    }

    /// <summary>
    /// Adds an approval request that was rejected with a note of two lines.
    /// </summary>
    /// <returns>The id of the request.</returns>
    public Task<string> AddRejectedApprovalAsync()
        => InTenantAsync(async services =>
        {
            var requests = services.GetRequiredService<IApprovalRequestManager>();
            var request = await requests.NewAsync();
            request.SubjectKind = "Journey";
            request.SubjectId = Guid.NewGuid().ToString("n");
            request.Title = "Pay run 1001";
            request.PolicyTitle = "Pay run approval";
            request.RequesterName = "Jordan Lee";
            request.Status = ApprovalStatus.Rejected;
            request.CreatedUtc = new DateTime(2026, 12, 1, 17, 0, 0, DateTimeKind.Utc);
            request.ClosedUtc = new DateTime(2026, 12, 2, 17, 0, 0, DateTimeKind.Utc);
            request.Decisions = [new ApprovalDecision { UserId = "journey-approver", UserName = "Casey Morgan", Kind = ApprovalDecisionKind.Reject, Note = NoteOfTwoLines, DecidedUtc = new DateTime(2026, 12, 2, 17, 0, 0, DateTimeKind.Utc) }];
            await requests.CreateAsync(request);

            return request.ItemId;
        });

    /// <summary>
    /// Adds a pay run whose approval was rejected with a note of two lines.
    /// </summary>
    /// <returns>The id of the pay run.</returns>
    public Task<string> AddRejectedPayRunAsync()
        => InTenantAsync(async services =>
        {
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.NewAsync();
            employer.Name = "Contoso";
            employer.Currency = "USD";
            await employers.CreateAsync(employer);

            var schedules = services.GetRequiredService<IPayScheduleManager>();
            var schedule = await schedules.NewAsync();
            schedule.Name = "Every two weeks";
            await schedules.CreateAsync(schedule);

            var runs = services.GetRequiredService<IPayRunManager>();
            var run = await runs.NewAsync();
            run.EmployerId = employer.ItemId;
            run.PayScheduleId = schedule.ItemId;
            run.Number = "1001";
            run.PeriodStart = new DateOnly(2026, 12, 7);
            run.PeriodEnd = new DateOnly(2026, 12, 20);
            run.PayDate = new DateOnly(2026, 12, 24);
            run.Status = PayRunStatus.Calculated;
            run.PreparedBy = "jordan";
            run.Issues = [new PayRunIssue { Message = $"The approval was rejected: {NoteOfTwoLines}" }];
            await runs.CreateAsync(run);

            return run.ItemId;
        });

    /// <summary>
    /// Adds a business account's order that was rejected with a note of two lines.
    /// </summary>
    /// <returns>The id of the order.</returns>
    public Task<string> AddRejectedOrderAsync()
        => InTenantAsync(async services =>
        {
            var decided = new DateTime(2026, 12, 2, 17, 0, 0, DateTimeKind.Utc);
            var order = new Order
            {
                ItemId = Guid.NewGuid().ToString("n")[..26],
                OrderNumber = "SO-10042",
                Currency = "USD",
                UserId = "journey-buyer",
                Status = OrderStatus.Canceled,
                CancelReason = OrderCancelReason.Rejected,
                CanceledUtc = decided,
                CustomerName = "Alex Rivera",
                Subtotal = 2400m,
                Total = 2400m,
                CreatedUtc = decided.AddDays(-1),
                ModifiedUtc = decided,
                Lines = [new OrderLine { LineId = "1", Title = "Standing desk", Quantity = 4, UnitPrice = 600m }],
                Approval = new OrderApproval { Status = OrderApprovalStatus.Rejected, RequestedBy = "Alex Rivera", RequestedUtc = decided.AddDays(-1), DecidedBy = "Casey Morgan", DecidedUtc = decided, Note = NoteOfTwoLines, Amount = 2400m, Currency = "USD" },
            };
            await services.GetRequiredService<IOrderStore>().CreateAsync(order);

            return order.ItemId;
        });

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;

    private async Task<Calendar> AddCalendarAsync(IServiceProvider services, string name)
    {
        var calendars = services.GetRequiredService<ICalendarService>();
        var calendar = await calendars.NewAsync(CalendarsConstants.Types.General);
        calendar.Name = $"{name} {Interlocked.Increment(ref _added)}";
        calendar.TimeZoneId = TimeZoneId;

        var created = await calendars.CreateAsync(calendar);

        Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Message)));

        return created.Value;
    }
}
