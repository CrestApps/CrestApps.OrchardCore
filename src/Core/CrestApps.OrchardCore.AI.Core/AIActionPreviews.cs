using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Lets a tool show first what another tool then does: the preview tool gives a token for what it showed, and the acting
/// tool works only with that token, while what it is about to do is still the same.
/// </summary>
public static class AIActionPreviews
{
    /// <summary>
    /// Gives a token for what was shown to the caller. It works once, only for them, for
    /// <see cref="AIActionPreviewTokens.Lifetime"/>.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <param name="purpose">What the token is for, such as <c>agreement-billing</c>.</param>
    /// <param name="fingerprint">What was shown, as <see cref="Fingerprint"/> makes it.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The token and when it expires in the caller's time zone, or nothing when the site can't keep tokens now.</returns>
    public static async Task<(string Token, string ExpiresAt)> IssueAsync(IServiceProvider services, string purpose, string fingerprint, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        if (services.GetService<IDistributedCache>() is not { } cache)
        {
            return default;
        }

        var (token, expiresUtc) = await AIActionPreviewTokens.IssueAsync(cache, purpose, GetScope(services, purpose), fingerprint, services.GetRequiredService<IClock>().UtcNow, cancellationToken);

        return (token, await AIModuleTools.ToLocalAsync(services.GetService<ILocalClock>(), expiresUtc));
    }

    /// <summary>
    /// Uses up the token of a preview, before the tool does what was shown.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <param name="purpose">What the token is for.</param>
    /// <param name="token">The token the model gave.</param>
    /// <param name="fingerprint">What the tool is about to do, as <see cref="Fingerprint"/> makes it.</param>
    /// <param name="refused">How a refusal starts, such as <c>Nothing was billed</c>.</param>
    /// <param name="previewToolName">The tool that gives the tokens.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>Why the tool can't go on, or <see langword="null"/>.</returns>
    public static async Task<string> TakeAsync(IServiceProvider services, string purpose, string token, string fingerprint, string refused, string previewToolName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        if (string.IsNullOrWhiteSpace(token))
        {
            return $"{refused}: call {previewToolName} first with the same arguments, show its result to the user, and pass the previewToken it returns. A token works once and expires 10 minutes after the preview.";
        }

        if (services.GetService<IDistributedCache>() is not { } cache || services.GetService<IDistributedLock>() is not { } locks)
        {
            return $"{refused}: the site can't check preview tokens right now. Do it on the page.";
        }

        var taken = await AIActionPreviewTokens.TakeAsync(cache, locks, purpose, GetScope(services, purpose), token, fingerprint, services.GetRequiredService<IClock>().UtcNow, cancellationToken);

        return Explain(taken, refused, previewToolName);
    }

    /// <summary>
    /// Keeps an exact list, or anything else a tool prepared, for the tool that acts on it, which then needs only the token.
    /// A person is asked about the list once, and what the tool does is what they were shown.
    /// </summary>
    /// <typeparam name="T">What is kept; it is stored as JSON.</typeparam>
    /// <param name="services">The services of the tool call.</param>
    /// <param name="purpose">What the token is for, such as <c>invoice-reminders</c>.</param>
    /// <param name="prepared">What was prepared and shown to the caller.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The token and when it expires in the caller's time zone, or nothing when the site can't keep tokens now.</returns>
    public static async Task<(string Token, string ExpiresAt)> PrepareAsync<T>(IServiceProvider services, string purpose, T prepared, CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(purpose);
        ArgumentNullException.ThrowIfNull(prepared);

        if (services.GetService<IDistributedCache>() is not { } cache)
        {
            return default;
        }

        var (token, expiresUtc) = await AIActionPreviewTokens.IssueAsync(cache, purpose, GetScope(services, purpose), Fingerprint(prepared), JsonSerializer.Serialize(prepared), services.GetRequiredService<IClock>().UtcNow, cancellationToken);

        return (token, await AIModuleTools.ToLocalAsync(services.GetService<ILocalClock>(), expiresUtc));
    }

    /// <summary>
    /// Reads what <see cref="PrepareAsync"/> kept, and leaves the token to be used: for the approval card of the call that
    /// brings it.
    /// </summary>
    /// <typeparam name="T">What was kept.</typeparam>
    /// <param name="services">The services of the tool call.</param>
    /// <param name="purpose">What the token is for.</param>
    /// <param name="token">The token the model gave.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>What was prepared, or <see langword="null"/> when the caller has no such token that still works.</returns>
    public static async Task<T> ReadPreparedAsync<T>(IServiceProvider services, string purpose, string token, CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        return services.GetService<IDistributedCache>() is { } cache &&
            await AIActionPreviewTokens.ReadContentAsync(cache, purpose, GetScope(services, purpose), token, services.GetRequiredService<IClock>().UtcNow, cancellationToken) is { } content
                ? JsonSerializer.Deserialize<T>(content)
                : null;
    }

    /// <summary>
    /// Uses up the token of what <see cref="PrepareAsync"/> kept, before the tool does it. A second call with the same token
    /// does nothing.
    /// </summary>
    /// <typeparam name="T">What was kept.</typeparam>
    /// <param name="services">The services of the tool call.</param>
    /// <param name="purpose">What the token is for.</param>
    /// <param name="token">The token the model gave.</param>
    /// <param name="refused">How a refusal starts, such as <c>Nothing was sent</c>.</param>
    /// <param name="prepareToolName">The tool that prepares and gives the tokens.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>What was prepared, or why the tool can't go on.</returns>
    public static async Task<(T Prepared, string Problem)> TakePreparedAsync<T>(IServiceProvider services, string purpose, string token, string refused, string prepareToolName, CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        if (services.GetService<IDistributedCache>() is not { } cache || services.GetService<IDistributedLock>() is not { } locks)
        {
            return (null, $"{refused}: the site can't check preview tokens right now. Do it on the page.");
        }

        var (taken, content) = await AIActionPreviewTokens.TakeContentAsync(cache, locks, purpose, GetScope(services, purpose), token, services.GetRequiredService<IClock>().UtcNow, cancellationToken);

        return taken == AIActionPreviewTokenResult.Taken
            ? (JsonSerializer.Deserialize<T>(content), null)
            : (null, Explain(taken, refused, prepareToolName));
    }

    private static string Explain(AIActionPreviewTokenResult taken, string refused, string previewToolName)
        => taken switch
        {
            AIActionPreviewTokenResult.Taken => null,
            AIActionPreviewTokenResult.Mismatch => $"{refused}: the previewToken was issued for other arguments, or something changed since the preview. Call {previewToolName} again with these arguments, show the result to the user, and use the new token.",
            AIActionPreviewTokenResult.Expired => $"{refused}: the previewToken expired. Call {previewToolName} again, show the result to the user, and use the new token.",
            AIActionPreviewTokenResult.Busy => $"{refused}: another call is using the same previewToken at this moment. Look again in your next message.",
            _ => $"{refused}: the previewToken is not one {previewToolName} issued to you, or it was already used or has expired. Call {previewToolName} again, show the result to the user, and use the new token.",
        };

    /// <summary>
    /// Sums up what is shown: it changes when any of it does.
    /// </summary>
    /// <param name="shown">The action and everything it works on.</param>
    /// <returns>The fingerprint.</returns>
    public static string Fingerprint(object shown)
    {
        ArgumentNullException.ThrowIfNull(shown);

        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(shown)));
    }

    private static string GetScope(IServiceProvider services, string purpose)
    {
        var caller = AIModuleTools.GetCaller(services);

        return $"{services.GetService<ShellSettings>()?.Name}|ai-tool:{purpose}|{caller?.FindFirstValue(ClaimTypes.NameIdentifier) ?? caller?.Identity?.Name}";
    }
}
