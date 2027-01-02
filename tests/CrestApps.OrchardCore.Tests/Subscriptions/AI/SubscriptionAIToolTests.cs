using CrestApps.Core.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Subscriptions.AI;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.Indexing;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Subscriptions.AI;

/// <summary>
/// The subscription, site provisioning and installment plan tools run for whoever may chat with the AI, signed in or not,
/// without checking permissions, call the services the pages they mirror call, say when nothing changed, never refund, queue a site retry for the background task, and
/// charge an installment only with its exact amount, currency and an unused idempotency key.
/// </summary>
public sealed class SubscriptionAIToolTests
{
    private readonly Subscription _subscription = new()
    {
        ItemId = "sub-1",
        Title = "Pro plan",
        OwnerId = "owner-1",
        Status = SubscriptionStatus.Active,
        Currency = "USD",
        Amount = 20m,
        BillingDuration = 1,
        CurrentPeriodEndUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
        NextBillingUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
        ProviderKey = "stripe",
        ProviderCustomerId = "cus_SECRET",
        ProviderSubscriptionId = "sub_provider",
        CheckoutSessionId = "session-secret",
        GuestContactEmail = "guest@example.com",
    };

    private ShellSettings _site;
    private ShellSettings[] _tenants = [];

    private readonly TenantProvisioningJob _abandoned = new()
    {
        ItemId = "job-1",
        TenantName = "bluebird",
        Status = TenantProvisioningStatus.Abandoned,
        AttemptCount = 5,
        ProtectedAdminPassword = "PROTECTED-PASSWORD",
        AdminEmail = "admin@bluebird.example.com",
        LastError = "Database unreachable",
        CreatedUtc = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
    };

    private readonly InstallmentPlan _plan = new()
    {
        ItemId = "plan-1",
        Title = "Season fee",
        OwnerId = "customer-1",
        CustomerName = "Thompson",
        CustomerEmail = "thompson@example.com",
        Currency = "USD",
        TotalAmount = 300m,
        InstallmentCount = 3,
        Status = InstallmentPlanStatus.Active,
        PaymentMethod = new() { ProviderKey = "stripe", PaymentMethodReference = "pm_SECRET", Brand = "visa", Last4 = "4242" },
        Payments =
        [
            new() { Number = 1, Amount = 100m, Status = InstallmentPaymentStatus.Paid, DueUtc = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc) },
            new() { Number = 2, Amount = 100m, Status = InstallmentPaymentStatus.Failed, DueUtc = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc) },
            new() { Number = 3, Amount = 100m, Status = InstallmentPaymentStatus.Scheduled, DueUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) },
        ],
    };

    private readonly Mock<ISubscriptionManager> _subscriptions = new();
    private readonly Mock<ISubscriptionLifecycleService> _lifecycle = new();
    private readonly Mock<ITenantProvisioningJobStore> _jobs = new();
    private readonly Mock<YesSqlSession> _session = new();
    private readonly Mock<IInstallmentPlanStore> _plans = new();
    private readonly Mock<IInstallmentPlanService> _planService = new();
    private readonly Mock<ITransactionManager> _transactions = new();
    private readonly Mock<ISavedPaymentMethodStore> _cards = new();
    private readonly MemoryDistributedCache _cache = new(Options.Create(new MemoryDistributedCacheOptions()));
    private SubscriptionQuery _subscriptionQuery;
    private CreateInstallmentPlanRequest _createRequest;

    public SubscriptionAIToolTests()
    {
        _subscriptions.Setup(manager => manager.FindByIdAsync("sub-1", It.IsAny<CancellationToken>())).ReturnsAsync(_subscription);
        _subscriptions.Setup(manager => manager.PageAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<SubscriptionQuery>(), It.IsAny<CancellationToken>()))
            .Callback((int _, int _, SubscriptionQuery query, CancellationToken _) => _subscriptionQuery = query)
            .ReturnsAsync(new PageResult<Subscription> { Count = 1, Entries = [_subscription] });
        _lifecycle.Setup(lifecycle => lifecycle.CancelAsync("sub-1", It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, bool atPeriodEnd, string _, string _, CancellationToken _) =>
            {
                _subscription.Status = SubscriptionStatus.Canceled;
                _subscription.CancelAtPeriodEnd = atPeriodEnd;

                return _subscription;
            });

        _jobs.Setup(store => store.FindByIdAsync("job-1", It.IsAny<CancellationToken>())).ReturnsAsync(_abandoned);
        _jobs.Setup(store => store.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([_abandoned]);

        _plans.Setup(store => store.FindByIdAsync("plan-1", It.IsAny<CancellationToken>())).ReturnsAsync(_plan);
        _plans.Setup(store => store.PageAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<InstallmentPlanQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PageResult<InstallmentPlan> { Count = 1, Entries = [_plan] });
        _planService.Setup(service => service.CancelAsync("plan-1", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => InstallmentPlanResult.Success(_plan));
        _planService.Setup(service => service.ChargeAsync("plan-1", 2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => InstallmentPlanResult.Success(_plan));
        _planService.Setup(service => service.CreateAsync(It.IsAny<CreateInstallmentPlanRequest>(), It.IsAny<CancellationToken>()))
            .Callback((CreateInstallmentPlanRequest request, CancellationToken _) => _createRequest = request)
            .ReturnsAsync(() => new InstallmentPlanResult().Fail(nameof(CreateInstallmentPlanRequest.InstallmentCount), "The balance is too small to split into that many payments."));
    }

    public static TheoryData<string> Tools => new()
    {
        ListSubscriptionsTool.TheName,
        GetSubscriptionTool.TheName,
        CancelSubscriptionTool.TheName,
        SetSubscriptionPausedTool.TheName,
        ListSiteProvisioningJobsTool.TheName,
        ResolveSiteProvisioningJobTool.TheName,
        ListInstallmentPlansTool.TheName,
        GetInstallmentPlanTool.TheName,
        CreateInstallmentPlanTool.TheName,
        ChargeInstallmentPaymentTool.TheName,
        CancelInstallmentPlanTool.TheName,
    };

    [Theory]
    [InlineData(CancelSubscriptionTool.TheName, true, "Cancel 'Pro plan' of $20.00 USD at the end of the period paid for, ")]
    [InlineData(CancelSubscriptionTool.TheName, false, "Cancel 'Pro plan' of $20.00 USD and end its access now. Nothing more is billed, and nothing is refunded.")]
    [InlineData(SetSubscriptionPausedTool.TheName, true, "Pause 'Pro plan': the customer is not billed $20.00 USD until it is resumed.")]
    [InlineData(SetSubscriptionPausedTool.TheName, false, "This will be refused: 'Pro plan' is not paused.")]
    public async Task TheApprovalCardOfASubscription_SaysWhatStops(string tool, bool flag, string expected)
    {
        // Act
        var said = await AgentToolTestContext.InvokeAsync(new ToolCallSentence<SubscriptionCallDescriber>(tool), Build(), new() { ["subscriptionId"] = "sub-1", ["atPeriodEnd"] = flag, ["paused"] = flag });

        // Assert
        Assert.StartsWith(expected, said, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ChargeInstallmentPaymentTool.TheName, 2, 100, "Charge Thompson $100.00 USD now with their saved payment method: payment 2 of the plan 'Season fee'.")]
    [InlineData(ChargeInstallmentPaymentTool.TheName, 2, 90, "This will be refused: payment 2 of the plan 'Season fee' is $100.00 USD, and the amount given is not.")]
    [InlineData(ChargeInstallmentPaymentTool.TheName, 1, 100, "This will be refused: the plan 'Season fee' has no such payment to collect.")]
    [InlineData(CancelInstallmentPlanTool.TheName, 0, 0, "Cancel the plan 'Season fee' of Thompson. Payments not yet received are not collected, and the $100.00 USD already received is not refunded.")]
    public async Task TheApprovalCardOfAnInstallmentPlan_SaysWhoPaysHowMuch(string tool, int number, double amount, string expected)
    {
        // Act
        var said = await AgentToolTestContext.InvokeAsync(new ToolCallSentence<SubscriptionCallDescriber>(tool), Build(), new() { ["planId"] = "plan-1", ["paymentNumber"] = number, ["amount"] = (decimal)amount, ["currency"] = "USD" });

        // Assert
        Assert.Equal(expected, said);
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task Tool_RunsForACallerWhoIsNotSignedIn(string toolName)
    {
        // Act
        var result = await InvokeAsync(toolName, Build(signedIn: false), Arguments(toolName));

        // Assert
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(ServiceInvocations());
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task Tool_RunsForACallerHoldingNoPermission_AndChecksNone(string toolName)
    {
        // Arrange
        var services = Build(authorize: (_, _) => false);

        // Act
        var result = await InvokeAsync(toolName, services, Arguments(toolName));

        // Assert
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
        Assert.NotEmpty(ServiceInvocations());
    }

    [Fact]
    public async Task ListSubscriptions_PassesTheStatusAndSearch_AndReturnsNoProviderReferences()
    {
        // Act
        var result = await InvokeAsync(ListSubscriptionsTool.TheName, Build(), new() { ["status"] = "pastDue", ["search"] = "Pro" });
        var wrong = await InvokeAsync(ListSubscriptionsTool.TheName, Build(), new() { ["status"] = "late" });
        var json = AgentToolTestContext.ReadJson(result);

        // Assert
        Assert.Equal(SubscriptionStatus.PastDue, _subscriptionQuery.Status);
        Assert.Equal("Pro", _subscriptionQuery.Search);
        Assert.Equal("sub-1", Assert.Single(json.GetProperty("items").EnumerateArray()).GetProperty("id").GetString());
        Assert.DoesNotContain("cus_SECRET", result, StringComparison.Ordinal);
        Assert.DoesNotContain("session-secret", result, StringComparison.Ordinal);
        Assert.DoesNotContain("guest@example.com", result, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was listed", wrong, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSubscription_SaysWhenTheAgreementIsNotFound()
    {
        // Act
        var result = await InvokeAsync(GetSubscriptionTool.TheName, Build(), new() { ["subscriptionId"] = "missing" });

        // Assert
        Assert.Contains("no subscription agreement has the id 'missing'", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancelSubscription_CancelsAsTheCaller_AndNeverRefunds()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(CancelSubscriptionTool.TheName, Build(), new()
        {
            ["subscriptionId"] = "sub-1",
            ["atPeriodEnd"] = true,
            ["reason"] = "Asked by phone",
        }));

        // Assert
        _lifecycle.Verify(lifecycle => lifecycle.CancelAsync("sub-1", true, "Asked by phone", AgentToolTestContext.UserId, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal("canceled", json.GetProperty("status").GetString());
        Assert.False(json.GetProperty("refunded").GetBoolean());
        Assert.Contains("stripe", json.GetProperty("provider").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancelSubscription_DoesNothing_WhenAlreadyCanceledTheSameWay()
    {
        // Arrange
        _subscription.Status = SubscriptionStatus.Canceled;
        _subscription.CancelAtPeriodEnd = false;

        // Act
        var result = await InvokeAsync(CancelSubscriptionTool.TheName, Build(), new() { ["subscriptionId"] = "sub-1", ["atPeriodEnd"] = false });

        // Assert
        Assert.Contains("already canceled", result, StringComparison.Ordinal);
        Assert.Empty(_lifecycle.Invocations);
    }

    /// <summary>
    /// An agreement resumed while its trial runs goes back to its trial, which the tool read as nothing having changed.
    /// </summary>
    [Theory]
    [InlineData(SubscriptionStatus.Active, "is active again")]
    [InlineData(SubscriptionStatus.Trialing, "is in its trial again")]
    public async Task SetSubscriptionPaused_SaysWhatAResumedAgreementWentBackTo(SubscriptionStatus resumedTo, string expected)
    {
        // Arrange
        _subscription.Status = SubscriptionStatus.Paused;
        _lifecycle.Setup(lifecycle => lifecycle.ResumeAsync("sub-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                _subscription.Status = resumedTo;

                return _subscription;
            });

        // Act
        var result = await InvokeAsync(SetSubscriptionPausedTool.TheName, Build(), new() { ["subscriptionId"] = "sub-1", ["paused"] = false });

        // Assert
        Assert.Contains(expected, result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetSubscriptionPaused_RefusesToResumeAnActiveAgreement()
    {
        // Act
        var result = await InvokeAsync(SetSubscriptionPausedTool.TheName, Build(), new() { ["subscriptionId"] = "sub-1", ["paused"] = false });

        // Assert
        Assert.StartsWith("Nothing was changed", result, StringComparison.Ordinal);
        Assert.Empty(_lifecycle.Invocations);
    }

    /// <summary>
    /// A finished job keeps a next time until its workflow event was raised. Nothing is attempted then.
    /// </summary>
    [Theory]
    [InlineData(TenantProvisioningStatus.Abandoned, false)]
    [InlineData(TenantProvisioningStatus.Failed, true)]
    public async Task ListSiteProvisioningJobs_NamesTheNextAttemptOnlyOfAJobThatHasOne(TenantProvisioningStatus status, bool hasOne)
    {
        // Arrange
        _abandoned.Status = status;
        _abandoned.NextAttemptUtc = new DateTime(2026, 11, 19, 13, 0, 0, DateTimeKind.Utc);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ListSiteProvisioningJobsTool.TheName, Build(), []));

        // Assert
        var job = Assert.Single(json.GetProperty("items").EnumerateArray().ToArray());
        Assert.Equal(hasOne, job.TryGetProperty("nextAttempt", out var next) && next.ValueKind != System.Text.Json.JsonValueKind.Null);
    }

    [Fact]
    public async Task ListSiteProvisioningJobs_NeverReturnsThePasswordOrTheAdministratorsEmail()
    {
        // Act
        var result = await InvokeAsync(ListSiteProvisioningJobsTool.TheName, Build(), new() { ["status"] = "abandoned" });
        var item = Assert.Single(AgentToolTestContext.ReadJson(result).GetProperty("items").EnumerateArray());

        // Assert
        Assert.Equal("bluebird", item.GetProperty("tenantName").GetString());
        Assert.True(item.GetProperty("canRetry").GetBoolean());
        Assert.DoesNotContain("PROTECTED-PASSWORD", result, StringComparison.Ordinal);
        Assert.DoesNotContain("admin@bluebird.example.com", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResolveSiteProvisioningJob_Retry_ResetsTheJobAndQueuesIt()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ResolveSiteProvisioningJobTool.TheName, Build(), new() { ["jobId"] = "job-1", ["action"] = "retry" }));

        // Assert
        Assert.Equal("queued", json.GetProperty("status").GetString());
        Assert.Equal(TenantProvisioningStatus.Pending, _abandoned.Status);
        Assert.Equal(0, _abandoned.AttemptCount);
        Assert.Null(_abandoned.NextAttemptUtc);
        _jobs.Verify(store => store.UpdateAsync(_abandoned, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ResolveSiteProvisioningJob_MarkCreated_NeedsTheSitesAddress()
    {
        // Act
        var missing = await InvokeAsync(ResolveSiteProvisioningJobTool.TheName, Build(), new() { ["jobId"] = "job-1", ["action"] = "markCreated" });
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ResolveSiteProvisioningJobTool.TheName, Build(), new()
        {
            ["jobId"] = "job-1",
            ["action"] = "markCreated",
            ["siteUrl"] = "https://bluebird.example.com",
        }));

        // Assert
        Assert.Contains("give the siteUrl", missing, StringComparison.Ordinal);
        Assert.Equal("succeeded", json.GetProperty("status").GetString());
        Assert.Equal("https://bluebird.example.com", _abandoned.SiteUrl);
        Assert.Null(_abandoned.LastError);
    }

    /// <summary>
    /// Issue 1799: a site that was refused waits for a person, who can close its job when they created the site by hand. The
    /// job still held the administrator's password.
    /// </summary>
    [Fact]
    public async Task ARefusedSiteProvisioningJob_SaysSinceWhenItNeedsAttention_AndCanBeMarkedAsCreated()
    {
        // Arrange
        _abandoned.Status = TenantProvisioningStatus.Failed;
        _abandoned.WaitingForPersonSinceUtc = new DateTime(2026, 11, 19, 8, 0, 0, DateTimeKind.Utc);

        // Act
        var item = Assert.Single(AgentToolTestContext.ReadJson(await InvokeAsync(ListSiteProvisioningJobsTool.TheName, Build(), new() { ["status"] = "failed" })).GetProperty("items").EnumerateArray());
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ResolveSiteProvisioningJobTool.TheName, Build(), new()
        {
            ["jobId"] = "job-1",
            ["action"] = "markCreated",
            ["siteUrl"] = "https://bluebird.example.com",
        }));

        // Assert
        Assert.Contains("2026", item.GetProperty("needsAttentionSince").GetString(), StringComparison.Ordinal);
        Assert.True(item.GetProperty("canMarkCreated").GetBoolean());
        Assert.Equal("succeeded", json.GetProperty("status").GetString());
        Assert.Null(_abandoned.ProtectedAdminPassword);
        Assert.Null(_abandoned.WaitingForPersonSinceUtc);
    }

    /// <summary>
    /// A site the job didn't create is connected to the purchase by those who may manage tenants, as on the page.
    /// </summary>
    [Fact]
    public async Task ResolveSiteProvisioningJob_MarkCreated_LeavesASiteMadeByHandToThoseWhoManageTenants()
    {
        // Arrange
        _tenants = [new ShellSettings { Name = "bluebird", RequestUrlHost = "bluebird.example.com" }.AsRunning()];

        // Act
        var result = await InvokeAsync(ResolveSiteProvisioningJobTool.TheName, Build(), new()
        {
            ["jobId"] = "job-1",
            ["action"] = "markCreated",
            ["siteUrl"] = "https://bluebird.example.com",
        });

        // Assert
        Assert.StartsWith("Nothing was done: the site at that address was not created by this job.", result, StringComparison.Ordinal);
        Assert.Equal(TenantProvisioningStatus.Abandoned, _abandoned.Status);
    }

    [Fact]
    public async Task ResolveSiteProvisioningJob_MarkCreated_SaysThatTheJobCouldNotBeSaved()
    {
        // Arrange
        _session.Setup(session => session.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("The database refused it."));

        // Act
        var result = await InvokeAsync(ResolveSiteProvisioningJobTool.TheName, Build(), new()
        {
            ["jobId"] = "job-1",
            ["action"] = "markCreated",
            ["siteUrl"] = "https://bluebird.example.com",
        });

        // Assert
        Assert.Contains("could not be saved, so it is still abandoned", result, StringComparison.Ordinal);
        Assert.Contains("Retry in your next message.", result, StringComparison.Ordinal);
        _session.Verify(session => session.CancelAsync(), Times.Once);
    }

    [Fact]
    public async Task ResolveSiteProvisioningJob_RefusesARetryWithoutThePassword()
    {
        // Arrange
        _abandoned.ProtectedAdminPassword = null;

        // Act
        var result = await InvokeAsync(ResolveSiteProvisioningJobTool.TheName, Build(), new() { ["jobId"] = "job-1", ["action"] = "retry" });

        // Assert
        Assert.Contains("no longer holds the administrator password", result, StringComparison.Ordinal);
        _jobs.Verify(store => store.UpdateAsync(It.IsAny<TenantProvisioningJob>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// The job stopped although its site is there. Told to create it by hand, the assistant would set up a second, empty one.
    /// </summary>
    [Fact]
    public async Task ResolveSiteProvisioningJob_WhenTheSiteExists_NeverSaysToCreateIt()
    {
        // Arrange
        _abandoned.ProtectedAdminPassword = null;
        _abandoned.LastError = "The site was created, but it could not be recorded with its subscription.";
        _site = new ShellSettings { Name = _abandoned.TenantName }.AsRunning();
        _site[SubscriptionConstants.ProvisioningJobSetting] = _abandoned.ItemId;

        // Act
        var result = await InvokeAsync(ResolveSiteProvisioningJobTool.TheName, Build(), new() { ["jobId"] = "job-1", ["action"] = "retry" });

        // Assert
        Assert.Contains("don't create it again", result, StringComparison.Ordinal);
        Assert.Contains(_abandoned.LastError, result, StringComparison.Ordinal);
        Assert.Contains("markCreated", result, StringComparison.Ordinal);
        Assert.DoesNotContain("create it by hand", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResolveSiteProvisioningJob_SaysAnUnpaidSiteWaitsForItsPayment_AndNeverToBuildItByHand()
    {
        // Arrange
        _abandoned.Status = TenantProvisioningStatus.AwaitingPayment;

        // Act
        var retry = await InvokeAsync(ResolveSiteProvisioningJobTool.TheName, Build(), new() { ["jobId"] = "job-1", ["action"] = "retry" });
        var markCreated = await InvokeAsync(ResolveSiteProvisioningJobTool.TheName, Build(), new() { ["jobId"] = "job-1", ["action"] = "markCreated", ["siteUrl"] = "https://bluebird.example.com" });

        // Assert
        Assert.Contains("waits for its payment", retry, StringComparison.Ordinal);
        Assert.Contains("Don't create it by hand.", retry, StringComparison.Ordinal);
        Assert.Contains("is awaitingPayment.", markCreated, StringComparison.Ordinal);
        Assert.DoesNotContain("Retry it instead", markCreated, StringComparison.Ordinal);
        Assert.Equal(TenantProvisioningStatus.AwaitingPayment, _abandoned.Status);
        _jobs.Verify(store => store.UpdateAsync(It.IsAny<TenantProvisioningJob>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetInstallmentPlan_DescribesTheCardWithoutItsReferences()
    {
        // Act
        var result = await InvokeAsync(GetInstallmentPlanTool.TheName, Build(), new() { ["planId"] = "plan-1" });
        var json = AgentToolTestContext.ReadJson(result);

        // Assert
        Assert.Equal(3, json.GetProperty("schedule").GetArrayLength());
        Assert.Equal("2026-11-01", json.GetProperty("nextPayment").GetProperty("due").GetString());
        Assert.Contains("4242", json.GetProperty("savedCard").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("pm_SECRET", result, StringComparison.Ordinal);
        Assert.DoesNotContain("thompson@example.com", result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "1881")]
    [InlineData("card-1", "4242")]
    public async Task GetInstallmentPlan_APlanThatFollowsTheDefault_NamesTodaysDefault(string savedPaymentMethodId, string expected)
    {
        // Arrange: the plan last read another card, which has expired since.
        SeedDefault(new SavedPaymentMethod { ProviderKey = "stripe", Brand = "visa", Last4 = "1881" });
        _plan.SavedPaymentMethodId = savedPaymentMethodId;

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(GetInstallmentPlanTool.TheName, Build(), new() { ["planId"] = "plan-1" }));

        // Assert
        Assert.Contains(expected, json.GetProperty("savedCard").GetString(), StringComparison.Ordinal);
        Assert.True(json.GetProperty("hasSavedCard").GetBoolean());
    }

    [Fact]
    public async Task GetInstallmentPlan_APlanThatFollowsTheDefault_WithNoneLeft_SaysThereIsNoCard()
    {
        // Arrange
        SeedDefault(null);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(GetInstallmentPlanTool.TheName, Build(), new() { ["planId"] = "plan-1" }));

        // Assert
        Assert.False(json.GetProperty("hasSavedCard").GetBoolean());
    }

    // The account that pays the plan keeps this payment method as its default today.
    private void SeedDefault(SavedPaymentMethod paymentMethod)
    {
        var account = new PartyRef(PartyKinds.Account, "acme");
        var transaction = new Transaction { ItemId = "tx-2", OwnerId = "customer-1" };
        transaction.SetPayer(account);

        _plan.CollectionMethod = InstallmentCollectionMethod.AutoCharge;
        _plan.Payments[1].TransactionId = "tx-2";
        _transactions.Setup(manager => manager.FindByIdAsync("tx-2", It.IsAny<CancellationToken>())).ReturnsAsync(transaction);
        _cards.Setup(store => store.GetDefaultAsync(account, It.IsAny<CancellationToken>()))
            .ReturnsAsync(paymentMethod is null ? null : new CustomerPaymentMethod { ItemId = "card-2", Owner = account, PaymentMethod = paymentMethod });
    }

    [Fact]
    public async Task CreateInstallmentPlan_PassesTheDateAsEntered_AndRelaysTheServicesErrors()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(CreateInstallmentPlanTool.TheName, Build(), Arguments(CreateInstallmentPlanTool.TheName)));

        // Assert
        Assert.Equal("customer-1", _createRequest.CustomerUserId);
        Assert.Null(_createRequest.NewCustomerEmail);
        Assert.Equal(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), _createRequest.FirstDueUtc);
        Assert.Equal(InstallmentFrequency.Monthly, _createRequest.Frequency);
        Assert.False(json.GetProperty("saved").GetBoolean());
        Assert.Equal("installmentCount", Assert.Single(json.GetProperty("errors").EnumerateArray()).GetProperty("field").GetString());
    }

    [Fact]
    public async Task ChargeInstallmentPayment_ChargesOnce_PerIdempotencyKey()
    {
        // Arrange
        var services = Build();

        // Act
        var first = AgentToolTestContext.ReadJson(await InvokeAsync(ChargeInstallmentPaymentTool.TheName, services, Arguments(ChargeInstallmentPaymentTool.TheName)));
        var again = await InvokeAsync(ChargeInstallmentPaymentTool.TheName, services, Arguments(ChargeInstallmentPaymentTool.TheName));

        // Assert
        Assert.Equal("pending", first.GetProperty("state").GetString());
        Assert.StartsWith("Nothing was charged again", again, StringComparison.Ordinal);
        _planService.Verify(service => service.ChargeAsync("plan-1", 2, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(99, "USD", "Give exactly that amount")]
    [InlineData(100, "EUR", "is in USD")]
    public async Task ChargeInstallmentPayment_RefusesAnAmountOrCurrencyThatIsNotThePayments(int amount, string currency, string expected)
    {
        // Arrange
        var arguments = Arguments(ChargeInstallmentPaymentTool.TheName);
        arguments["amount"] = (decimal)amount;
        arguments["currency"] = currency;

        // Act
        var result = await InvokeAsync(ChargeInstallmentPaymentTool.TheName, Build(), arguments);

        // Assert
        Assert.StartsWith("Nothing was charged", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(_planService.Invocations);
    }

    [Fact]
    public async Task ChargeInstallmentPayment_NeedsAnIdempotencyKey()
    {
        // Arrange
        var arguments = Arguments(ChargeInstallmentPaymentTool.TheName);
        arguments.Remove("idempotencyKey");

        // Act
        var result = await InvokeAsync(ChargeInstallmentPaymentTool.TheName, Build(), arguments);

        // Assert
        Assert.Contains("idempotencyKey", result, StringComparison.Ordinal);
        Assert.Empty(_planService.Invocations);
    }

    [Fact]
    public async Task CancelInstallmentPlan_RefusesAFinishedPlan()
    {
        // Arrange
        _plan.Status = InstallmentPlanStatus.Completed;

        // Act
        var result = await InvokeAsync(CancelInstallmentPlanTool.TheName, Build(), new() { ["planId"] = "plan-1" });

        // Assert
        Assert.Contains("already completed", result, StringComparison.Ordinal);
        Assert.Empty(_planService.Invocations);
    }

    private static Dictionary<string, object> Arguments(string toolName)
        => toolName switch
        {
            GetSubscriptionTool.TheName => new() { ["subscriptionId"] = "sub-1" },
            CancelSubscriptionTool.TheName => new() { ["subscriptionId"] = "sub-1", ["atPeriodEnd"] = true },
            SetSubscriptionPausedTool.TheName => new() { ["subscriptionId"] = "sub-1", ["paused"] = true },
            ResolveSiteProvisioningJobTool.TheName => new() { ["jobId"] = "job-1", ["action"] = "retry" },
            GetInstallmentPlanTool.TheName or CancelInstallmentPlanTool.TheName => new() { ["planId"] = "plan-1" },
            CreateInstallmentPlanTool.TheName => new()
            {
                ["title"] = "Season fee",
                ["customerUserId"] = "customer-1",
                ["currency"] = "USD",
                ["totalAmount"] = 1200m,
                ["downPaymentAmount"] = 200m,
                ["installmentCount"] = 5,
                ["frequency"] = "monthly",
                ["firstDueDate"] = "2026-12-01",
                ["collectionMethod"] = "autoCharge",
            },
            ChargeInstallmentPaymentTool.TheName => new()
            {
                ["planId"] = "plan-1",
                ["paymentNumber"] = 2,
                ["amount"] = 100m,
                ["currency"] = "USD",
                ["idempotencyKey"] = "charge-plan-1-2",
            },
            _ => [],
        };

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc));

        services.AddSingleton(_subscriptions.Object);
        services.AddSingleton(_lifecycle.Object);
        services.AddSingleton(_jobs.Object);
        services.AddSingleton(_plans.Object);
        services.AddSingleton(_planService.Object);
        services.AddSingleton(_transactions.Object);
        services.AddSingleton(_cards.Object);
        services.AddSingleton(clock.Object);
        services.AddSingleton(_session.Object);
        services.AddSingleton(Mock.Of<IShellHost>(host => host.GetAllSettings() == _tenants && host.TryGetSettings(_abandoned.TenantName, out _site) == (_site != null)));
        services.AddSingleton(Mock.Of<IShellSettingsManager>());
        services.AddSingleton(TestSecurity.Granting(SubscriptionPermissions.ManageSubscriptions));
        services.AddSingleton(provider => TestPaymentRelease.Create(_jobs.Object, Mock.Of<ISubscriptionManager>(), provider.GetRequiredService<IShellHost>(), clock.Object));
        services.AddSingleton(TestSiteSettings.WithBaseUrl(null));
        services.AddSingleton<TenantProvisioningFollowUp>();
        services.AddSingleton<IDistributedCache>(_cache);
        services.AddSingleton<IDistributedLock>(new FakeDistributedLock());

        return services.BuildServiceProvider();
    }

    private IEnumerable<object> ServiceInvocations()
        => _subscriptions.Invocations
            .Concat(_lifecycle.Invocations)
            .Concat(_jobs.Invocations)
            .Concat(_plans.Invocations)
            .Concat(_planService.Invocations)
            .Cast<object>();

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
    {
        AIFunction tool = toolName switch
        {
            ListSubscriptionsTool.TheName => new ListSubscriptionsTool(),
            GetSubscriptionTool.TheName => new GetSubscriptionTool(),
            CancelSubscriptionTool.TheName => new CancelSubscriptionTool(),
            SetSubscriptionPausedTool.TheName => new SetSubscriptionPausedTool(),
            ListSiteProvisioningJobsTool.TheName => new ListSiteProvisioningJobsTool(),
            ResolveSiteProvisioningJobTool.TheName => new ResolveSiteProvisioningJobTool(),
            ListInstallmentPlansTool.TheName => new ListInstallmentPlansTool(),
            GetInstallmentPlanTool.TheName => new GetInstallmentPlanTool(),
            CreateInstallmentPlanTool.TheName => new CreateInstallmentPlanTool(),
            ChargeInstallmentPaymentTool.TheName => new ChargeInstallmentPaymentTool(),
            _ => new CancelInstallmentPlanTool(),
        };

        return AgentToolTestContext.InvokeAsync(tool, services, arguments);
    }
}
