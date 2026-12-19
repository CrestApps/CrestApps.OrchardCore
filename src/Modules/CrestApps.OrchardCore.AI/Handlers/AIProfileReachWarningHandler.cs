using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.AI.Handlers;

/// <summary>
/// Warns the person saving an AI profile that callers who are not signed in can reach it while it has tools that are not
/// marked safe for them. Runs on every save path that goes through the profile manager: the admin editor, the Profile
/// Builder, the AI profiles API, recipes, deployments and the AI tools. Saving is not refused here: the AI tools refuse
/// such a change themselves, and a visitor is never offered a tool they may not call.
/// </summary>
internal sealed class AIProfileReachWarningHandler : CatalogEntryHandlerBase<AIProfile>
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly INotifier _notifier;
    private readonly AIToolDefinitionOptions _toolDefinitions;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileReachWarningHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The service provider, used to reach the reach providers only when needed.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor; background work shows no warning.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public AIProfileReachWarningHandler(
        IServiceProvider serviceProvider,
        IHttpContextAccessor httpContextAccessor,
        INotifier notifier,
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IHtmlLocalizer<AIProfileReachWarningHandler> htmlLocalizer)
    {
        _serviceProvider = serviceProvider;
        _httpContextAccessor = httpContextAccessor;
        _notifier = notifier;
        _toolDefinitions = toolDefinitions.Value;
        H = htmlLocalizer;
    }

    /// <inheritdoc/>
    public override Task CreatedAsync(CreatedContext<AIProfile> context, CancellationToken cancellationToken = default)
        => WarnAsync(context.Model, cancellationToken);

    /// <inheritdoc/>
    public override Task UpdatedAsync(UpdatedContext<AIProfile> context, CancellationToken cancellationToken = default)
        => WarnAsync(context.Model, cancellationToken);

    internal async Task WarnAsync(AIProfile profile, CancellationToken cancellationToken)
    {
        if (profile is null || _httpContextAccessor.HttpContext is null)
        {
            return;
        }

        var notSafe = AIProfileReach.GetNotSafeForVisitors(profile, _toolDefinitions);

        if (notSafe.Count == 0)
        {
            return;
        }

        var reach = await AIProfileReach.GetUntrustedReachAsync(_serviceProvider, profile, cancellationToken);

        if (reach.Count == 0)
        {
            return;
        }

        await _notifier.WarningAsync(H["Callers who are not signed in can reach the AI profile '{0}': {1}. It has {2}, which are not marked safe for them. Remove them, or close the profile to such callers.",
            string.IsNullOrWhiteSpace(profile.DisplayText) ? profile.Name : profile.DisplayText,
            string.Join("; ", reach),
            string.Join(", ", notSafe)]);
    }
}
