using System.Net;
using System.Text;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Stripe;

namespace CrestApps.OrchardCore.Tests.Stripe;

/// <summary>
/// A change of plan at Stripe: what Stripe is asked, for which moment, and how its answers are read.
/// </summary>
public sealed class StripeSubscriptionChangeTests
{
    private static readonly DateTime _moment = new(2027, 4, 11, 9, 30, 0, DateTimeKind.Utc);

    private readonly StripeHandler _stripe = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task APreview_AsksStripeForTheInvoice_AndSplitsItInChargeAndCredit()
    {
        // Act
        var preview = await CreateProvider().PreviewUpdateAsync(Context(), Token);

        // Assert
        Assert.Equal((true, 60m, 18m, 42m), (preview.Succeeded, preview.Charge, preview.Credit, preview.DueNow));
        var body = _stripe.Find("/v1/invoices/create_preview");
        Assert.Contains("subscription=sub_1", body, StringComparison.Ordinal);
        Assert.Contains($"subscription_details[proration_date]={Seconds(_moment)}", body, StringComparison.Ordinal);
        Assert.Contains("subscription_details[items][0][id]=si_1", body, StringComparison.Ordinal);
        Assert.Contains("subscription_details[items][0][price_data][unit_amount]=9000", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AChange_IsChargedForTheMomentThatWasShown_AndFailsWhenItIsNotPaid()
    {
        var result = await CreateProvider().UpdateRecurringAsync(Context(), Token);

        Assert.True(result.Succeeded, result.ErrorMessage);
        var body = _stripe.Find("/v1/subscriptions/sub_1");
        Assert.Contains($"proration_date={Seconds(_moment)}", body, StringComparison.Ordinal);
        Assert.Contains("payment_behavior=error_if_incomplete", body, StringComparison.Ordinal);
        Assert.Contains("metadata[plan_change_id]=change-1", body, StringComparison.Ordinal);
        Assert.DoesNotContain("trial_end", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AChangeThatWaits_BillsItsFirstPeriodWhenThePaidOneEnds()
    {
        var context = Context();
        context.Proration = RecurringProrationBehavior.None;
        context.ProrationUtc = null;
        context.RequiresPayment = false;
        context.FirstBillingUtc = _moment.AddDays(20);

        await CreateProvider().UpdateRecurringAsync(context, Token);

        var body = _stripe.Find("/v1/subscriptions/sub_1");
        Assert.Contains($"trial_end={Seconds(_moment.AddDays(20))}", body, StringComparison.Ordinal);
        Assert.Contains("proration_behavior=none", body, StringComparison.Ordinal);
        Assert.DoesNotContain("payment_behavior", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.PaymentRequired, "card_error", true, false)]
    [InlineData(HttpStatusCode.BadRequest, "invalid_request_error", false, false)]
    [InlineData(HttpStatusCode.InternalServerError, "api_error", false, true)]
    public async Task ARefusal_IsToldFromAnAnswerThatMayStillCome(HttpStatusCode status, string type, bool isPaymentRefused, bool isUncertain)
    {
        _stripe.Failure = (status, type);

        var result = await CreateProvider().UpdateRecurringAsync(Context(), Token);

        Assert.Equal((false, isPaymentRefused, isUncertain), (result.Succeeded, result.IsPaymentRefused, result.IsUncertain));
    }

    private static UpdateRecurringPaymentContext Context()
        => new()
        {
            ProviderSubscriptionId = "sub_1",
            Amount = 90m,
            Currency = "USD",
            Interval = new BillingDurationKey(DurationType.Month, 1),
            Description = "Pro",
            Proration = RecurringProrationBehavior.AlwaysInvoice,
            ProrationUtc = _moment,
            RequiresPayment = true,
            IdempotencyKey = "change-1",
            Metadata = new Dictionary<string, string> { ["plan_change_id"] = "change-1" },
        };

    private static long Seconds(DateTime utc)
        => new DateTimeOffset(utc).ToUnixTimeSeconds();

    private StripeRecurringPaymentProvider CreateProvider()
        => new(
            new StripeSubscriptionService(new StripeClient("sk_test_change", httpClient: new SystemNetHttpClient(new HttpClient(_stripe), maxNetworkRetries: 0)), new TestClock(_moment)),
            new StripeCheckoutCustomerResolver(Mock.Of<IStripeCustomerService>()),
            NullLogger<StripeRecurringPaymentProvider>.Instance, new PassThroughStringLocalizer<StripeRecurringPaymentProvider>());

    // Answers as Stripe does, and remembers what was asked.
    private sealed class StripeHandler : HttpMessageHandler
    {
        private readonly List<(string Path, string Body)> _posts = [];

        public (HttpStatusCode Status, string Type)? Failure { get; set; }

        public string Find(string path)
            => Assert.Single(_posts, post => post.Path == path).Body;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri.AbsolutePath;

            if (request.Method == HttpMethod.Post)
            {
                _posts.Add((path, WebUtility.UrlDecode(await request.Content.ReadAsStringAsync(cancellationToken))));

                if (path == "/v1/subscriptions/sub_1" && Failure is { } failure)
                {
                    return Respond("""{"error":{"type":"TYPE","message":"No."}}""".Replace("TYPE", failure.Type, StringComparison.Ordinal), failure.Status);
                }
            }

            return Respond(path switch
            {
                "/v1/invoices/create_preview" => """
                    {"object":"invoice","currency":"usd","amount_due":4200,"lines":{"object":"list","data":[
                        {"object":"line_item","amount":6000,"discount_amounts":[]},
                        {"object":"line_item","amount":-2000,"discount_amounts":[{"amount":-200}]}]}}
                    """,
                "/v1/products" or "/v1/products/search" when request.Method == HttpMethod.Get => """{"object":"list","data":[]}""",
                "/v1/subscriptions/sub_1" => """{"object":"subscription","id":"sub_1","status":"active","items":{"object":"list","data":[{"id":"si_1","object":"subscription_item"}]}}""",
                _ => """{"object":"product","id":"prod_1"}""",
            });
        }

        private static HttpResponseMessage Respond(string json, HttpStatusCode status = HttpStatusCode.OK)
            => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
