using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Stripe.Core;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Checkout;

/// <summary>
/// Stripe for the journeys: its API, which pays every payment it is asked about, and its script, whose card box confirms
/// every payment. Nothing leaves the test.
/// </summary>
internal static class JourneyStripe
{
    private const string Script = """
        window.Stripe = function (publishableKey) {
            return {
                elements: function () {
                    return {
                        create: function () {
                            return {
                                mount: function (selector) {
                                    document.querySelector(selector).textContent = 'Card number';
                                },
                                on: function () { }
                            };
                        },
                        getElement: function () { return null; }
                    };
                },
                confirmCardPayment: async function (clientSecret) {
                    return { paymentIntent: { id: clientSecret.split('_secret')[0], status: 'succeeded' } };
                }
            };
        };
        """;

    /// <summary>
    /// Gets the secret key each payment was asked for with, by the payment's id.
    /// </summary>
    public static ConcurrentDictionary<string, string> Keys { get; } = [];

    /// <summary>
    /// Answers the calls of the Stripe module.
    /// </summary>
    /// <param name="services">The tenant services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddJourneyStripe(this IServiceCollection services)
        => services.PostConfigure<HttpClientFactoryOptions>(StripeConstants.HttpClientName, options => options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = new Answers()));

    /// <summary>
    /// Answers a page's request for Stripe's script.
    /// </summary>
    /// <param name="context">The browser context of the page.</param>
    public static Task RouteScriptAsync(IBrowserContext context)
        => context.RouteAsync("https://js.stripe.com/**", route => route.FulfillAsync(new RouteFulfillOptions { ContentType = "text/javascript", Body = Script }));

    private sealed class Answers : HttpMessageHandler
    {
        private static readonly ConcurrentDictionary<string, JsonObject> _payments = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri.AbsolutePath;
            JsonObject answer = null;

            if (request.Method == HttpMethod.Post && path == "/v1/payment_intents")
            {
                var form = QueryHelpers.ParseQuery(await request.Content.ReadAsStringAsync(cancellationToken));
                var id = "pi_" + Guid.NewGuid().ToString("N");
                var metadata = new JsonObject();

                foreach (var (name, value) in form.Where(field => field.Key.StartsWith("metadata[", StringComparison.Ordinal)))
                {
                    metadata[name["metadata[".Length..^1]] = value.ToString();
                }

                answer = new JsonObject
                {
                    ["id"] = id,
                    ["object"] = "payment_intent",
                    ["client_secret"] = id + "_secret_journey",
                    ["amount"] = long.Parse(form["amount"], CultureInfo.InvariantCulture),
                    ["amount_received"] = long.Parse(form["amount"], CultureInfo.InvariantCulture),
                    ["currency"] = form["currency"].ToString(),
                    ["status"] = "succeeded",
                    ["livemode"] = request.Headers.Authorization.Parameter.StartsWith("sk_live", StringComparison.Ordinal),
                    ["metadata"] = metadata,
                };

                _payments[id] = answer;
                Keys[id] = request.Headers.Authorization.Parameter;
            }
            else if (_payments.TryGetValue(path[(path.LastIndexOf('/') + 1)..], out var payment) && Keys[payment["id"].GetValue<string>()] == request.Headers.Authorization.Parameter)
            {
                // Like Stripe, a payment is known only to the key of the mode it was made in.
                answer = payment;
            }

            return new HttpResponseMessage(answer is null ? HttpStatusCode.NotFound : HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new StringContent(answer?.ToJsonString() ?? """{"error":{"type":"invalid_request_error","message":"No such object."}}""", Encoding.UTF8, "application/json"),
            };
        }
    }
}
