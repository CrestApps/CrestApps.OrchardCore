using System.Net;
using System.Text;
using CrestApps.OrchardCore.MailingLists.Mailchimp;
using CrestApps.OrchardCore.Plaid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace CrestApps.OrchardCore.PlaywrightTests.Infrastructure;

/// <summary>
/// Mailchimp and Plaid for the journeys: both answer every request with what a working account gets, and nothing leaves
/// the test.
/// </summary>
internal static class JourneyProviders
{
    /// <summary>
    /// The id of the only Mailchimp audience.
    /// </summary>
    public const string AudienceId = "a1b2c3d4e5";

    /// <summary>
    /// Answers the calls of the Mailchimp and Plaid modules.
    /// </summary>
    /// <param name="services">The tenant services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddJourneyProviders(this IServiceCollection services)
    {
        foreach (var name in new[] { MailchimpConstants.HttpClientName, PlaidConstants.HttpClientName })
        {
            // After the module's own configuration, whose handler checks the address and then calls it.
            services.PostConfigure<HttpClientFactoryOptions>(name, options => options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = new Answers()));
        }

        return services;
    }

    private sealed class Answers : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            var body = path switch
            {
                _ when path.EndsWith("/lists", StringComparison.Ordinal) => $$"""{"lists":[{"id":"{{AudienceId}}","name":"Customers"}]}""",
                _ when path.EndsWith("/webhooks", StringComparison.Ordinal) => """{"id":"journey-webhook"}""",
                _ when path.EndsWith("/link/token/create", StringComparison.Ordinal) => """{"link_token":"link-sandbox-journey","expiration":"2030-01-01T00:00:00Z","request_id":"journey"}""",
                _ => "{}",
            };

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
        }
    }
}
