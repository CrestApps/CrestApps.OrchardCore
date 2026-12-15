using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Helpers for the password confirmation (<see cref="IPasswordConfirmation"/>): the local page it comes back to, and the
/// answer work that is not a page action, such as an AI tool, gives before the password is confirmed.
/// </summary>
public static class PasswordConfirmationRequests
{
    /// <summary>
    /// Returns the page for a page action: the page itself for a GET; for a form posted after the confirmation ran out,
    /// the page the form was on.
    /// </summary>
    /// <param name="request">The request of the action.</param>
    /// <returns>A local path.</returns>
    public static string ForAction(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return HttpMethods.IsGet(request.Method)
            ? request.PathBase + request.Path + request.QueryString
            : ForReferrer(request);
    }

    /// <summary>
    /// Returns the page a request came from, such as the admin page an AI chat runs on (its connection's request), or
    /// the site's home page when the request names no page of this site.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>A local path.</returns>
    public static string ForReferrer(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (Uri.TryCreate(request.Headers.Referer.ToString(), UriKind.Absolute, out var referer)
            && string.Equals(referer.Host, request.Host.Host, StringComparison.OrdinalIgnoreCase))
        {
            return referer.PathAndQuery;
        }

        return request.PathBase + "/";
    }

    /// <summary>
    /// For work that is not a page action, such as an AI tool that shows pay in a chat: returns what to tell the person
    /// when they haven't confirmed their password within <see cref="IPasswordConfirmation.Window"/>, with the link that
    /// asks for it and comes back to the page the request came from; or <see langword="null"/> when they have. Without
    /// the confirmation service the answer is always a refusal, as <c>[ConfirmPassword]</c> refuses a page.
    /// </summary>
    /// <param name="httpContext">The request the work runs in, such as a chat connection's.</param>
    /// <param name="what">What is private, starting with a capital, such as "Pay".</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The answer to give instead, or <see langword="null"/> when the password is confirmed.</returns>
    public static async Task<string> DescribeUnconfirmedAsync(HttpContext httpContext, string what, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(what);

        if (httpContext?.RequestServices.GetService(typeof(IPasswordConfirmation)) is not IPasswordConfirmation confirmation)
        {
            return $"{what} can't be shown here, because this site can't ask for the password first. Open the admin page instead.";
        }

        if (await confirmation.IsConfirmedAsync(httpContext.User, cancellationToken))
        {
            return null;
        }

        var link = confirmation.GetConfirmationUrl(ForReferrer(httpContext.Request));
        var minutes = (int)Math.Round(confirmation.Window.TotalMinutes);

        return $"{what} is private: the user must confirm their password first. Give them this link: {link} . After that they can come back to the chat and ask again within {minutes} minutes.";
    }
}
