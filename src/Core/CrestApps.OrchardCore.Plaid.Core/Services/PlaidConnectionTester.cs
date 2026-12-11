using CrestApps.OrchardCore.Plaid.Models;

namespace CrestApps.OrchardCore.Plaid.Services;

/// <summary>
/// How a test of the Plaid settings ended.
/// </summary>
public enum PlaidConnectionTestOutcome
{
    /// <summary>
    /// Plaid answered: the settings work.
    /// </summary>
    Works,

    /// <summary>
    /// Plaid is not set up: no client id, or no secret that holds the Plaid secret.
    /// </summary>
    NotSetUp,

    /// <summary>
    /// Plaid refused the settings.
    /// </summary>
    Refused,

    /// <summary>
    /// Plaid could not be reached from this server.
    /// </summary>
    Unreachable,
}

/// <summary>
/// What a test of the Plaid settings found. It never holds the secret or a token.
/// </summary>
/// <param name="Outcome">How the test ended.</param>
/// <param name="Environment">The environment the settings point to, when they are set up.</param>
/// <param name="ErrorType">Plaid's error type, when Plaid refused the settings.</param>
/// <param name="ErrorCode">Plaid's error code, when Plaid refused the settings.</param>
public sealed record PlaidConnectionTestResult(PlaidConnectionTestOutcome Outcome, PlaidEnvironment? Environment = null, string ErrorType = null, string ErrorCode = null);

/// <summary>
/// Tests the Plaid settings as the Test button of Settings › Plaid does: it asks Plaid for a link token with the site's
/// credentials and says whether Plaid answered. The link token is thrown away.
/// </summary>
public sealed class PlaidConnectionTester
{
    private readonly IPlaidCredentialsProvider _credentialsProvider;
    private readonly IPlaidLinkSite _linkSite;
    private readonly PlaidClient _client;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaidConnectionTester"/> class.
    /// </summary>
    /// <param name="credentialsProvider">The site's Plaid credentials.</param>
    /// <param name="linkSite">Builds the link token request of the site.</param>
    /// <param name="client">The Plaid client.</param>
    public PlaidConnectionTester(IPlaidCredentialsProvider credentialsProvider, IPlaidLinkSite linkSite, PlaidClient client)
    {
        _credentialsProvider = credentialsProvider;
        _linkSite = linkSite;
        _client = client;
    }

    /// <summary>
    /// Tests the settings.
    /// </summary>
    /// <param name="userId">The id of the person who tests them, sent to Plaid as the link token's user.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What the test found.</returns>
    public async Task<PlaidConnectionTestResult> TestAsync(string userId, CancellationToken cancellationToken = default)
    {
        var credentials = await _credentialsProvider.GetAsync(cancellationToken);

        if (credentials is null)
        {
            return new PlaidConnectionTestResult(PlaidConnectionTestOutcome.NotSetUp);
        }

        try
        {
            var request = await _linkSite.CreateLinkTokenRequestAsync(string.IsNullOrEmpty(userId) ? "settings-test" : userId, cancellationToken);

            await _client.CreateLinkTokenAsync(credentials, request, cancellationToken);

            return new PlaidConnectionTestResult(PlaidConnectionTestOutcome.Works, credentials.Environment);
        }
        catch (PlaidApiException exception)
        {
            return new PlaidConnectionTestResult(PlaidConnectionTestOutcome.Refused, credentials.Environment, exception.Error.ErrorType, exception.ErrorCode);
        }
        catch (HttpRequestException)
        {
            return new PlaidConnectionTestResult(PlaidConnectionTestOutcome.Unreachable, credentials.Environment);
        }
    }
}
