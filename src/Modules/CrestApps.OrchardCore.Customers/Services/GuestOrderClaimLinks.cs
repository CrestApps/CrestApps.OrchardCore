using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Customers.Services;

/// <summary>
/// Asks for a guest-order claim link and e-mails it (see <see cref="GuestOrderClaims"/>, which reads and follows it).
/// </summary>
/// <remarks>
/// Asking answers the same whether or not guest orders were placed with the address, and takes the same time: the
/// request builds the link either way, and looking for guest customers and sending the e-mail run after the response,
/// so a slow mail server can't tell anyone the address bought here. Each request counts toward the user's limit and the
/// network's.
/// </remarks>
public sealed class GuestOrderClaimLinks
{
    private readonly GuestOrderClaims _claims;
    private readonly ICustomerStore _customerStore;
    private readonly IAttemptLimiter _limiter;
    private readonly ICommerceEmailSender _emailSender;
    private readonly SiteUrlGenerator _siteUrls;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IShellHost _shellHost;
    private readonly ShellSettings _shellSettings;
    private readonly ILogger _logger;

    // Nothing retries the send, so the log says so instead of leaving it to the after-response work's generic message.
    internal const string NotSentMessage = "A guest-order claim link could not be e-mailed and is not sent again; the user can ask for a new one from their orders.";

    internal readonly IStringLocalizer S;

    public GuestOrderClaimLinks(
        GuestOrderClaims claims,
        ICustomerStore customerStore,
        IAttemptLimiter limiter,
        ICommerceEmailSender emailSender,
        SiteUrlGenerator siteUrls,
        IHttpContextAccessor httpContextAccessor,
        IShellHost shellHost,
        ShellSettings shellSettings,
        ILogger<GuestOrderClaimLinks> logger,
        IStringLocalizer<GuestOrderClaimLinks> stringLocalizer)
    {
        _claims = claims;
        _customerStore = customerStore;
        _limiter = limiter;
        _emailSender = emailSender;
        _siteUrls = siteUrls;
        _httpContextAccessor = httpContextAccessor;
        _shellHost = shellHost;
        _shellSettings = shellSettings;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// E-mails a link to the account's address, when guest customers bought with it. The answer is the same whether or
    /// not they did. Each request counts toward the user's limit and the network's.
    /// </summary>
    /// <param name="account">The signed-in user.</param>
    /// <param name="networkKey">The key of the network the request came from.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<GuestOrderClaimRequestResult> RequestAsync(User account, string networkKey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (!GuestOrderClaims.CanRequest(account))
        {
            return GuestOrderClaimRequestResult.AlreadyConfirmed;
        }

        if (!_emailSender.CanSend)
        {
            return GuestOrderClaimRequestResult.EmailUnavailable;
        }

        if (!(await _limiter.AcquireAsync(GuestOrderClaimConstants.NetworkAttemptPolicy, networkKey ?? string.Empty, cancellationToken)).Allowed ||
            !(await _limiter.AcquireAsync(GuestOrderClaimConstants.UserAttemptPolicy, account.UserId, cancellationToken)).Allowed)
        {
            return GuestOrderClaimRequestResult.TooManyRequests;
        }

        // The link is built whether or not guest orders were placed with the address, and the rest runs after the
        // response, so the answer takes the same time either way. It is built from the site's base URL only, never the
        // request's Host: the account holder sends this request, and a Host they chose would send the token in the
        // address owner's mail to their own server.
        var url = await _siteUrls.GetSiteUrlAsync(GuestOrderClaimConstants.ConfirmRouteName, new { token = _claims.CreateToken(account) });

        if (string.IsNullOrEmpty(url))
        {
            _logger.LogWarning("The guest-order claim link could not be built (the site's base URL is not set), so it was not sent.");

            return GuestOrderClaimRequestResult.Requested;
        }

        var email = account.Email;

        RunAfterResponse(serviceProvider => serviceProvider.GetRequiredService<GuestOrderClaimLinks>().SendLinkAsync(email, url));

        return GuestOrderClaimRequestResult.Requested;
    }

    /// <summary>
    /// E-mails a built link to <paramref name="email"/> when guest customers bought with it. It runs after the response
    /// to the request that asked for it. Nothing retries a link that couldn't be sent: the failure is logged, and the
    /// user asks for a new one, within the request limits.
    /// </summary>
    /// <param name="email">The account's address.</param>
    /// <param name="url">The link.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    internal async Task SendLinkAsync(string email, string url, CancellationToken cancellationToken = default)
    {
        bool sent;

        try
        {
            if ((await _customerStore.ListGuestsByEmailAsync(email, cancellationToken)).Count == 0)
            {
                return;
            }

            sent = await SendAsync(email, url, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, NotSentMessage);

            return;
        }

        if (!sent)
        {
            _logger.LogWarning(NotSentMessage);
        }
    }

    private Task<bool> SendAsync(string email, string url, CancellationToken cancellationToken)
        => _emailSender.SendAsync(new CommerceEmail
        {
            Kind = GuestOrderClaimConstants.EmailKind,
            To = email,
            Reference = "Guest order claim",
        }, _ =>
        {
            var encoder = HtmlEncoder.Default;
            var subject = S["Add your guest orders to your account"].Value;
            var text = S["Someone signed in to an account on our store asked to add the orders placed as a guest with this email address to the account. If that was you, open the link below while signed in to that account. It works for a day. If it wasn't you, ignore this email: nothing changes."].Value;

            return Task.FromResult(new CommerceEmailContent
            {
                Subject = subject,
                Text = text + Environment.NewLine + Environment.NewLine + url,
                Html = "<p>" + encoder.Encode(text) + "</p><p><a href=\"" + encoder.Encode(url) + "\">" + encoder.Encode(S["Add my guest orders"].Value) + "</a></p>",
                Values = new Dictionary<string, string> { ["Url"] = url },
            });
        }, cancellationToken);

    // In a request whose response hasn't started, the work runs once the response is sent, in a fresh scope; otherwise,
    // as a deferred task of the current scope.
    private void RunAfterResponse(Func<IServiceProvider, Task> work)
    {
        if (_httpContextAccessor.HttpContext is { Response.HasStarted: false } httpContext)
        {
            AfterResponseWork.Schedule(httpContext, _shellHost, _shellSettings, scope => work(scope.ServiceProvider), _logger);

            return;
        }

        ShellScope.AddDeferredTask(scope => work(scope.ServiceProvider));
    }
}
