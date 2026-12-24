using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.Consent.Unsubscribe;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Outreach;
using CrestApps.OrchardCore.Marketing.Services;
using CrestApps.OrchardCore.Marketing.ViewModels;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Outreach.Core.Services;
using CrestApps.OrchardCore.Outreach.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Outreach;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Fluid.Values;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Documents;
using OrchardCore.Liquid;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Commerce;

/// <summary>
/// Customers' purchases count each paid order and refund once, and a campaign goes only to a segment's customers who
/// accept marketing, each with their own unsubscribe link.
/// </summary>
public sealed class MarketingTests
{
    private static readonly DateTime _now = new(2026, 10, 20, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task AnOrder_CountsOnce_AndARefundComesOffOnce()
    {
        var service = new CustomerPurchasesService(Mock.Of<ICustomerPurchasesStore>(), SiteService(), Clock(), Mock.Of<IShopperCurrency>(), Mock.Of<IOrderStore>(), Mock.Of<global::YesSql.ISession>());
        var purchases = new CustomerPurchases { ItemId = "customer-1" };
        var order = new Order
        {
            ItemId = "order-1",
            CustomerId = "customer-1",
            Status = OrderStatus.Paid,
            Currency = "USD",
            Subtotal = 100m,
            Total = 108m,
            PaidUtc = _now.AddDays(-100),
            BillingAddress = new CrestApps.OrchardCore.Addresses.Models.Address { Country = "de" },
        };

        Assert.True(await service.ApplyAsync(purchases, order, TestContext.Current.CancellationToken));
        Assert.False(await service.ApplyAsync(purchases, order, TestContext.Current.CancellationToken));

        order.Refunds.Add(new OrderRefund { RefundId = "refund-1", Amount = 8m, Currency = "USD" });

        Assert.True(await service.ApplyAsync(purchases, order, TestContext.Current.CancellationToken));
        Assert.False(await service.ApplyAsync(purchases, order, TestContext.Current.CancellationToken));

        Assert.Equal(1, purchases.OrderCount);
        Assert.Equal(100m, purchases.TotalSpent);
        Assert.Equal(_now.AddDays(-100), purchases.LastOrderUtc);
        Assert.Equal("DE", purchases.Country);
    }

    [Fact]
    public async Task ACampaign_GoesOnlyToCustomersWhoAcceptMarketing_WithTheirUnsubscribeLink()
    {
        // Arrange
        var segment = new Segment { ItemId = "lapsed", Rules = new SegmentRules { LastOrderAtLeastDaysAgo = 90 } };
        var campaign = new Campaign { ItemId = "winback", Name = "Win back", SegmentId = "lapsed", SenderAddress = MarketingMessagingDoubles.SenderAddress, Subject = "We miss you", Body = "<p>Come back</p>", Status = CampaignStatus.Sending };
        var sent = new List<MessagingDirectSendRequest>();
        await using var harness = await CreateCampaignHarnessAsync(campaign, segment, sent);

        // Act
        var started = await StartSendingAsync(harness, campaign);
        await harness.ProcessDueAsync();

        // Assert
        Assert.True(started);
        Assert.False(string.IsNullOrEmpty(campaign.OutreachRunId));

        // Sent as a broadcast on the Email Messaging Channel, from the campaign's address, with the HTML as written, its
        // text for the workspace, and its own unsubscribe link for the one-click headers.
        var message = Assert.Single(sent);
        Assert.Equal("sam@example.com", message.ContactAddress);
        Assert.Equal((OmnichannelConstants.Channels.Email, MarketingMessagingDoubles.SenderAddress, MessagingOutboundPurpose.Broadcast), (message.Channel, message.ServiceAddress, message.Purpose));
        Assert.Contains("https://store.example.com/email-preferences?token=", message.HtmlBody);
        Assert.StartsWith("https://store.example.com/email-preferences?token=", message.UnsubscribeUrl);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(message.UnsubscribeUrl), message.HtmlBody);
        Assert.Equal("Come back", message.Body.Split('\n')[0]);
        Assert.Equal((1, 2, 0, CampaignStatus.Sent), (campaign.Sent, campaign.Skipped, campaign.Failed, campaign.Status));
        Assert.NotNull(campaign.CompletedUtc);

        // The link opens the e-mail preferences page for the customer's address and all marketing.
        const string LinkStart = "email-preferences?token=";
        var start = message.HtmlBody.IndexOf(LinkStart, StringComparison.Ordinal) + LinkStart.Length;
        var token = message.HtmlBody.Substring(start, message.HtmlBody.IndexOf('"', start) - start);

        Assert.True(harness.Services.GetRequiredService<IUnsubscribeLinks>().TryRead(Uri.UnescapeDataString(System.Net.WebUtility.HtmlDecode(token)), out var ticket));
        Assert.Equal("sam@example.com", ticket.Address);
        Assert.Equal(UnsubscribeScopeKinds.AllMarketing, ticket.Scope.Kind);

        // Links sent before the preferences page are still read; a forged one isn't.
        Assert.Null(harness.Services.GetRequiredService<CampaignService>().ReadUnsubscribeToken("forged"));
    }

    [Fact]
    public async Task ACustomerWhoUnsubscribedAfterThePageWasRead_IsSkipped_ThroughTheConsentService()
    {
        // Arrange
        var segment = new Segment { ItemId = "lapsed", Rules = new SegmentRules() };
        var campaign = new Campaign { ItemId = "winback", SegmentId = "lapsed", Subject = "Hi", Body = "<p>Hi</p>", Status = CampaignStatus.Sending };
        var sent = new List<MessagingDirectSendRequest>();
        var consent = new Mock<IConsentService>();
        consent
            .Setup(service => service.GetAsync(It.IsAny<ConsentQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ConsentQuery query, CancellationToken _) =>
                query is { Channel: ConsentChannels.Email, ContactKind: ConsentContactKinds.Customer, ContactId: "yes", Purpose: ConsentPurposes.Marketing }
                    ? ConsentStatus.OptedOutBy("customer-marketing")
                    : ConsentStatus.NotOptedOut);
        await using var harness = await CreateCampaignHarnessAsync(campaign, segment, sent, consent: consent.Object);

        // Act
        await StartSendingAsync(harness, campaign);
        await harness.ProcessDueAsync();

        // Assert
        Assert.Empty(sent);
        Assert.Equal((0, 3, 0, CampaignStatus.Sent), (campaign.Sent, campaign.Skipped, campaign.Failed, campaign.Status));
    }

    [Fact]
    public async Task ACampaignHalfSentBeforeTheEngine_ResumesAtItsCursor_WithItsCounts()
    {
        // Arrange
        var segment = new Segment { ItemId = "lapsed", Rules = new SegmentRules() };
        var campaign = new Campaign { ItemId = "winback", SegmentId = "lapsed", Subject = "Hi", Body = "<p>Hi</p>", Status = CampaignStatus.Sending, Cursor = "2", Sent = 5, Skipped = 1 };
        var sent = new List<MessagingDirectSendRequest>();
        await using var harness = await CreateCampaignHarnessAsync(campaign, segment, sent, cursor: "2");

        // Act
        await StartSendingAsync(harness, campaign);
        await harness.ProcessDueAsync();

        // Assert
        Assert.Single(sent);
        Assert.Equal((6, 3, CampaignStatus.Sent), (campaign.Sent, campaign.Skipped, campaign.Status));
    }

    [Fact]
    public async Task ACampaignWhoseEmailIsRefused_CountsTheFailure()
    {
        // Arrange
        var segment = new Segment { ItemId = "lapsed", Rules = new SegmentRules() };
        var campaign = new Campaign { ItemId = "winback", SegmentId = "lapsed", Subject = "Hi", Body = "<p>Hi</p>", Status = CampaignStatus.Sending };
        await using var harness = await CreateCampaignHarnessAsync(campaign, segment, [], emailSucceeds: false);

        // Act
        await StartSendingAsync(harness, campaign);
        await harness.ProcessDueAsync();

        // Assert
        Assert.Equal((0, 2, 1, CampaignStatus.Sent), (campaign.Sent, campaign.Skipped, campaign.Failed, campaign.Status));
    }

    [Fact]
    public async Task AnEmailTheAddressHoldsBack_IsWaiting_NotSent_UntilTheOutboxSendsIt()
    {
        // Arrange
        var segment = new Segment { ItemId = "lapsed", Rules = new SegmentRules { LastOrderAtLeastDaysAgo = 90 } };
        var campaign = new Campaign { ItemId = "winback", Name = "Win back", SegmentId = "lapsed", SenderAddress = MarketingMessagingDoubles.SenderAddress, Subject = "We miss you", Body = "<p>Come back</p>", Status = CampaignStatus.Sending };
        var sent = new List<MessagingDirectSendRequest>();
        await using var harness = await CreateCampaignHarnessAsync(campaign, segment, sent, hold: "sam@example.com");

        // Act
        await StartSendingAsync(harness, campaign);
        await harness.ProcessDueAsync();

        // Assert: the run accepted the e-mail, which waits in the messaging outbox, counted under the campaign's run.
        Assert.Equal((1, 1, 0, CampaignStatus.Sent), (campaign.Sent, campaign.Queued, campaign.Failed, campaign.Status));
        Assert.Equal(campaign.OutreachRunId, Assert.Single(sent).BroadcastId);

        var outcomes = new MessagingBroadcastQueueOutcomes();
        var waiting = CampaignProgress.From(campaign, outcomes.Find(campaign.OutreachRunId));

        Assert.Equal((0, 1, 0), (waiting.Sent, waiting.Queued, waiting.Failed));
        Assert.Equal(CampaignStatus.Sending, new CampaignSummaryViewModel { Campaign = campaign, Progress = waiting }.DisplayStatus);

        // Act: the outbox sends the held e-mail.
        outcomes.RecordQueuedOutcome(campaign.OutreachRunId, sent: 1, failed: 0);
        var done = CampaignProgress.From(campaign, outcomes.Find(campaign.OutreachRunId));

        // Assert
        Assert.Equal((1, 0, 0), (done.Sent, done.Queued, done.Failed));
        Assert.Equal(CampaignStatus.Sent, new CampaignSummaryViewModel { Campaign = campaign, Progress = done }.DisplayStatus);
    }

    [Theory]
    [InlineData("sam@example.com", false, true)]
    [InlineData("sam@example.com", true, false)]
    [InlineData(null, false, false)]
    public async Task ASentCampaign_CancelsOnlyWhileE_mailsStillWait_AndItsRunStops(string hold, bool heldOneWentOut, bool cancels)
    {
        // Arrange: every recipient was processed, so the run completed; with an e-mail held back it still waits, until
        // the outbox sends it (the campaign's Queued count stays, the outbox's outcome tells it went).
        var segment = new Segment { ItemId = "lapsed", Rules = new SegmentRules { LastOrderAtLeastDaysAgo = 90 } };
        var campaign = new Campaign { ItemId = "winback", Name = "Win back", SegmentId = "lapsed", SenderAddress = MarketingMessagingDoubles.SenderAddress, Subject = "We miss you", Body = "<p>Come back</p>", Status = CampaignStatus.Sending };
        var outcomes = new MessagingBroadcastQueueOutcomes();
        await using var harness = await CreateCampaignHarnessAsync(campaign, segment, [], hold: hold, outcomes: outcomes);

        await StartSendingAsync(harness, campaign);
        await harness.ProcessDueAsync();
        Assert.Equal(CampaignStatus.Sent, campaign.Status);

        if (heldOneWentOut)
        {
            outcomes.RecordQueuedOutcome(campaign.OutreachRunId, sent: 1, failed: 0);
        }

        // Act
        bool canceled;

        await using (var scope = harness.Services.CreateAsyncScope())
        {
            canceled = await scope.ServiceProvider.GetRequiredService<CampaignService>().CancelAsync(campaign, TestContext.Current.CancellationToken);
            await scope.ServiceProvider.GetRequiredService<global::YesSql.ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert: the run is canceled, so the messaging outbox drops the e-mail still waiting.
        Assert.Equal(cancels, canceled);
        Assert.Equal(cancels ? CampaignStatus.Canceled : CampaignStatus.Sent, campaign.Status);
        Assert.Equal(cancels ? OutreachRunStatus.Canceled : OutreachRunStatus.Completed, (await harness.GetRunAsync(campaign.OutreachRunId)).Status);
    }

    [Fact]
    public void AHeldEmailTheOutboxGivesUpOn_IsFailed_NotSent()
    {
        // Arrange: three e-mails were accepted, two of them held back, and one failed at once.
        var campaign = new Campaign { ItemId = "c", OutreachRunId = "run-1", Status = CampaignStatus.Sent, Sent = 3, Queued = 2, Skipped = 4, Failed = 1 };
        var outcomes = new MessagingBroadcastQueueOutcomes();

        // Act: the outbox sent one of the held e-mails and gave up on the other.
        outcomes.RecordQueuedOutcome("run-1", sent: 1, failed: 1);
        var progress = CampaignProgress.From(campaign, outcomes.Find("run-1"));

        // Assert
        Assert.Equal(new CampaignProgress(Sent: 2, Queued: 0, Skipped: 4, Failed: 2), progress);
    }

    [Fact]
    public async Task ACanceledCampaign_StopsItsRun()
    {
        // Arrange
        var segment = new Segment { ItemId = "lapsed", Rules = new SegmentRules() };
        var campaign = new Campaign { ItemId = "winback", SegmentId = "lapsed", Subject = "Hi", Body = "<p>Hi</p>", Status = CampaignStatus.Sending };
        var sent = new List<MessagingDirectSendRequest>();
        await using var harness = await CreateCampaignHarnessAsync(campaign, segment, sent);
        await StartSendingAsync(harness, campaign);

        // Act
        await using (var scope = harness.Services.CreateAsyncScope())
        {
            Assert.True(await scope.ServiceProvider.GetRequiredService<CampaignService>().CancelAsync(campaign, TestContext.Current.CancellationToken));
            await scope.ServiceProvider.GetRequiredService<global::YesSql.ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await harness.ProcessDueAsync();

        // Assert
        Assert.Empty(sent);
        Assert.Equal(CampaignStatus.Canceled, campaign.Status);
        Assert.Equal(OutreachRunStatus.Canceled, (await harness.GetRunAsync(campaign.OutreachRunId)).Status);
    }

    [Fact]
    public async Task CanSend_IsFalse_UntilTheBusinessHasAnEmailAddress()
    {
        // Arrange
        await using var without = await CreateCampaignHarnessAsync(new Campaign { ItemId = "c" }, new Segment(), [], emailProvider: false);
        await using var with = await CreateCampaignHarnessAsync(new Campaign { ItemId = "c" }, new Segment(), []);

        // Act
        var cannotSend = await without.Services.GetRequiredService<CampaignService>().CanSendAsync();
        var canSend = await with.Services.GetRequiredService<CampaignService>().CanSendAsync();
        var senders = await with.Services.GetRequiredService<CampaignService>().ListSenderAddressesAsync();

        // Assert
        Assert.False(cannotSend);
        Assert.True(canSend);

        // Only the addresses used for e-mail are offered; the phone number is not.
        Assert.Equal([MarketingMessagingDoubles.SenderAddress], senders.Select(sender => sender.Value));
        Assert.NotNull(await with.Services.GetRequiredService<CampaignService>().FindSenderAddressAsync(" NEWS@store.example.com "));
        Assert.Null(await with.Services.GetRequiredService<CampaignService>().FindSenderAddressAsync("+15550100"));
    }

    [Fact]
    public void Marketing_SendsThroughTheEmailMessagingChannel_AndItsServicesAreNotOptional()
    {
        // Arrange
        var feature = typeof(CampaignService).Assembly.GetCustomAttributes(typeof(global::OrchardCore.Modules.Manifest.FeatureAttribute), false)
            .Cast<global::OrchardCore.Modules.Manifest.FeatureAttribute>()
            .Single(attribute => attribute.GetType() == typeof(global::OrchardCore.Modules.Manifest.FeatureAttribute) && attribute.Id == CrestApps.OrchardCore.Marketing.MarketingConstants.Feature);

        // Act
        var optional = typeof(CampaignService).GetConstructors().Single().GetParameters().Where(parameter => parameter.IsOptional).Select(parameter => parameter.Name);

        // Assert
        Assert.Contains(MessagingConstants.Feature.Email, feature.Dependencies);
        Assert.Contains(OrchardCoreFeatureIds.Liquid, feature.Dependencies);
        Assert.Contains(CrestApps.OrchardCore.Outreach.OutreachConstants.Feature, feature.Dependencies);
        Assert.Empty(optional);
    }

    [Fact]
    public async Task ThePreview_RendersAMadeUpRecipient_WithTheUnsubscribeLinkAdded()
    {
        // Arrange
        await using var harness = await CreateCampaignHarnessAsync(new Campaign { ItemId = "c" }, new Segment(), []);
        var service = harness.Services.GetRequiredService<CampaignService>();

        // Act
        var (subject, html) = await service.RenderPreviewAsync(new Campaign { Subject = " Hello ", Body = "<p>Hi</p>" });

        // Assert
        Assert.Equal("Hello", subject);
        Assert.StartsWith("<p>Hi</p>", html);
        Assert.Contains("href=\"#unsubscribe\"", html);
    }

    [Fact]
    public async Task ThePreview_AsSomeoneWhoGaveNoName_HasNoNameToGreet_AndKeepsTheSampleOrders()
    {
        // Arrange: the Liquid keeps the values it was given.
        var values = new Dictionary<string, FluidValue>();
        var liquid = new Mock<ILiquidTemplateManager>();
        liquid.Setup(value => value.RenderStringAsync(It.IsAny<string>(), It.IsAny<TextEncoder>(), It.IsAny<object>(), It.IsAny<IEnumerable<KeyValuePair<string, FluidValue>>>()))
            .Returns<string, TextEncoder, object, IEnumerable<KeyValuePair<string, FluidValue>>>((template, _, _, properties) =>
            {
                foreach (var (key, value) in properties)
                {
                    values[key] = value;
                }

                return Task.FromResult(template);
            });

        await using var harness = await CreateCampaignHarnessAsync(new Campaign { ItemId = "c" }, new Segment(), [], liquid: liquid.Object);
        var service = harness.Services.GetRequiredService<CampaignService>();

        // Act
        await service.RenderPreviewAsync(new Campaign { Subject = "Hi", Body = "<p>Hi</p>" }, withoutName: true);

        // Assert
        var customer = Assert.IsType<CampaignCustomer>(values["Customer"].ToObjectValue(new Fluid.TemplateContext()));
        var recipient = Assert.IsType<CampaignRecipient>(values["Recipient"].ToObjectValue(new Fluid.TemplateContext()));

        Assert.Equal((string.Empty, string.Empty, string.Empty), (customer.FirstName, customer.Name, recipient.Name));
        Assert.Equal((3, CampaignService.SampleEmail), (customer.OrderCount, recipient.Email));
    }

    [Fact]
    public async Task ThePreview_OfANewCampaignWithNoSubjectOrBodyYet_IsEmpty_NotAnError()
    {
        // Arrange: Orchard Core's Liquid renders an empty template as null.
        var liquid = new Mock<ILiquidTemplateManager>();
        liquid.Setup(value => value.RenderStringAsync(It.IsAny<string>(), It.IsAny<TextEncoder>(), It.IsAny<object>(), It.IsAny<IEnumerable<KeyValuePair<string, FluidValue>>>()))
            .Returns<string, TextEncoder, object, IEnumerable<KeyValuePair<string, FluidValue>>>((template, _, _, _) => Task.FromResult(string.IsNullOrWhiteSpace(template) ? null : template));

        await using var harness = await CreateCampaignHarnessAsync(new Campaign { ItemId = "c" }, new Segment(), [], liquid: liquid.Object);

        // Act
        var (subject, html) = await harness.Services.GetRequiredService<CampaignService>().RenderPreviewAsync(new Campaign());

        // Assert
        Assert.Equal(string.Empty, subject);
        Assert.Contains("href=\"#unsubscribe\"", html);
    }

    [Fact]
    public async Task ACampaignsText_IsItsHtmlWithoutWhatAMailClientHides_WithWhereItsLinksGo()
    {
        // Arrange
        var segment = new Segment { ItemId = "lapsed", Rules = new SegmentRules { LastOrderAtLeastDaysAgo = 90 } };
        var campaign = new Campaign { ItemId = "sale", Name = "Sale", SegmentId = "lapsed", SenderAddress = MarketingMessagingDoubles.SenderAddress, Subject = "Sale", Body = "<style>p{color:red}</style><p>Hi Sam,</p><p><a href=\"https://store.example.com/sale\">Shop the sale</a></p>", Status = CampaignStatus.Sending };
        var sent = new List<MessagingDirectSendRequest>();
        await using var harness = await CreateCampaignHarnessAsync(campaign, segment, sent);

        // Act
        await StartSendingAsync(harness, campaign);
        await harness.ProcessDueAsync();

        // Assert: the workspace shows the words and where each link goes, never the e-mail's CSS.
        var text = Assert.Single(sent).Body;

        Assert.StartsWith("Hi Sam,", text);
        Assert.Contains("Shop the sale (https://store.example.com/sale)", text);
        Assert.DoesNotContain("color:red", text);
    }

    [Fact]
    public async Task AScheduledCampaign_WhoseAddressCantSendBulkMailWhenItStarts_GoesBackToADraft_WithoutARun()
    {
        // Arrange: the address could send bulk mail when the campaign was scheduled, but by the time it starts it sends
        // through a transport that can't add the one-click unsubscribe headers.
        var segment = new Segment { ItemId = "lapsed", Rules = new SegmentRules { LastOrderAtLeastDaysAgo = 90 } };
        var campaign = new Campaign { ItemId = "winback", Name = "Win back", SegmentId = "lapsed", SenderAddress = MarketingMessagingDoubles.SenderAddress, Subject = "We miss you", Body = "<p>Come back</p>", Status = CampaignStatus.Scheduled, ScheduledUtc = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
        var check = new Mock<IBulkSendCheck>();
        check.Setup(value => value.CheckAsync(OmnichannelConstants.Channels.Email, MarketingMessagingDoubles.SenderAddress, It.IsAny<CancellationToken>()))
            .ReturnsAsync("The address can't add the List-Unsubscribe header.");
        var sent = new List<MessagingDirectSendRequest>();
        await using var harness = await CreateCampaignHarnessAsync(campaign, segment, sent, bulkSendCheck: check.Object);

        // Act
        var started = await StartSendingAsync(harness, campaign);
        await harness.ProcessDueAsync();

        // Assert
        Assert.False(started);
        Assert.Equal(CampaignStatus.Draft, campaign.Status);
        Assert.Null(campaign.StartedUtc);
        Assert.True(string.IsNullOrEmpty(campaign.OutreachRunId));
        Assert.Empty(sent);
    }

    private static async Task<bool> StartSendingAsync(OutreachTestHarness harness, Campaign campaign)
    {
        await using var scope = harness.Services.CreateAsyncScope();

        var started = await scope.ServiceProvider.GetRequiredService<CampaignService>().StartSendingAsync(campaign, TestContext.Current.CancellationToken);
        await scope.ServiceProvider.GetRequiredService<global::YesSql.ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        return started;
    }

    private static Task<OutreachTestHarness> CreateCampaignHarnessAsync(Campaign campaign, Segment segment, List<MessagingDirectSendRequest> sent, string cursor = null, bool emailSucceeds = true, bool emailProvider = true, IConsentService consent = null, ILiquidTemplateManager liquid = null, string hold = null, MessagingBroadcastQueueOutcomes outcomes = null, IBulkSendCheck bulkSendCheck = null)
    {
        var campaigns = new Mock<ICampaignStore>();
        campaigns.Setup(store => store.FindByIdAsync(campaign.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(campaign);

        var segments = new Mock<ISegmentStore>();
        segments.Setup(store => store.FindByIdAsync(segment.ItemId ?? string.Empty, It.IsAny<CancellationToken>())).ReturnsAsync(segment);

        var purchases = new Mock<ICustomerPurchasesStore>();
        purchases.Setup(store => store.ListAsync(segment.Rules, It.IsAny<DateTime>(), cursor, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CustomerPurchases { Id = 3, ItemId = "yes" }, new CustomerPurchases { Id = 4, ItemId = "no" }, new CustomerPurchases { Id = 5, ItemId = "gone" }]);

        var customers = new Mock<ICustomerStore>();
        customers.Setup(store => store.FindByIdAsync("yes", It.IsAny<CancellationToken>())).ReturnsAsync(new Customer { ItemId = "yes", Email = "sam@example.com", FirstName = "Sam", AcceptsMarketing = true });
        customers.Setup(store => store.FindByIdAsync("no", It.IsAny<CancellationToken>())).ReturnsAsync(new Customer { ItemId = "no", Email = "kim@example.com", AcceptsMarketing = false });
        customers.Setup(store => store.FindByIdAsync("gone", It.IsAny<CancellationToken>())).ReturnsAsync(new Customer { ItemId = "gone", Email = "lee@example.com", AcceptsMarketing = true, Status = CustomerStatus.Anonymized });

        // The Liquid passes the template through, so the test reads what the campaign adds to it.
        if (liquid is null)
        {
            var passThrough = new Mock<ILiquidTemplateManager>();
            passThrough.Setup(value => value.RenderStringAsync(It.IsAny<string>(), It.IsAny<TextEncoder>(), It.IsAny<object>(), It.IsAny<IEnumerable<KeyValuePair<string, FluidValue>>>()))
                .Returns<string, TextEncoder, object, IEnumerable<KeyValuePair<string, FluidValue>>>((template, _, _, _) => Task.FromResult(template));
            liquid = passThrough.Object;
        }

        return OutreachTestHarness.CreateAsync(services =>
        {
            services.AddSingleton(campaigns.Object);
            services.AddSingleton(segments.Object);
            services.AddSingleton(purchases.Object);
            services.AddSingleton(customers.Object);
            services.AddSingleton(liquid);
            services.AddSingleton(SiteService());
            services.AddSingleton(SignedLinkDoubles.Tokens());
            services.AddScoped<IUnsubscribeLinks, UnsubscribeLinks>();
            services.AddSingleton<IStringLocalizer<CampaignService>>(new PassThroughStringLocalizer<CampaignService>());
            services.AddScoped<CampaignService>();
            services.AddScoped<CampaignProgressReader>();
            services.AddSingleton(QueueOutcomes(outcomes ?? new MessagingBroadcastQueueOutcomes()));
            MarketingMessagingDoubles.AddMessagingSender(services, sent, emailSucceeds, emailProvider, hold);
            services.AddOutreachAudienceSource<MarketingSegmentAudienceSource>();
            services.AddOutreachTemplateRenderer<MarketingCampaignTemplateRenderer>();
            services.AddOutreachRunObserver<MarketingCampaignRunObserver>();

            if (consent is not null)
            {
                services.AddSingleton(consent);
            }

            if (bulkSendCheck is not null)
            {
                services.AddSingleton(bulkSendCheck);
            }
        });
    }

    private static IDocumentManager<MessagingBroadcastQueueOutcomes> QueueOutcomes(MessagingBroadcastQueueOutcomes outcomes)
    {
        var manager = new Mock<IDocumentManager<MessagingBroadcastQueueOutcomes>>();
        manager.Setup(value => value.GetOrCreateImmutableAsync(It.IsAny<Func<Task<MessagingBroadcastQueueOutcomes>>>())).ReturnsAsync(outcomes);

        return manager.Object;
    }

    private static IClock Clock()
    {
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(_now);

        return clock.Object;
    }

    private static ISiteService SiteService()
    {
        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<CheckoutSettings>()).Returns(new CheckoutSettings { Currency = "USD" });
        site.SetupGet(value => value.SiteName).Returns("Contoso");
        site.SetupGet(value => value.BaseUrl).Returns("https://store.example.com");
        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        return siteService.Object;
    }
}
