using System.Security.Claims;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Suggestions.AuditTrail;

/// <summary>
/// The Audit Trail events of AI suggestions (PSA lane hardening-2, gap G6): a person's decision on a suggestion
/// (accepted, rejected or undone) and a suggestion applied on its own. Writing a suggestion is not an audit event; the
/// suggestion keeps who asked for it.
/// </summary>
internal sealed class AISuggestionsAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    public const string CategoryName = "AISuggestions";
    public const string Decided = "AISuggestionDecided";

    public void Configure(AuditTrailOptions options)
    {
        options.For<AISuggestionsAuditTrailEvents>(CategoryName, S => S["AI suggestions"])
            .WithEvent(Decided, S => S["AI suggestion decided"], S => S["An AI suggestion was accepted, rejected, undone or applied on its own."], enableByDefault: true);
    }
}

/// <summary>
/// What the Audit Trail keeps of a decision on an AI suggestion: never its text or input.
/// </summary>
public sealed class AISuggestionAuditData
{
    /// <summary>Gets or sets the kind of suggestion.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets the record the suggestion is about.</summary>
    public string Subject { get; set; }

    /// <summary>Gets or sets the status before the decision.</summary>
    public string From { get; set; }

    /// <summary>Gets or sets the decision.</summary>
    public string To { get; set; }

    /// <summary>Gets or sets the model that wrote the suggestion.</summary>
    public string Model { get; set; }

    /// <summary>Gets or sets the user who asked for the suggestion.</summary>
    public string RequestedBy { get; set; }
}

/// <summary>
/// Writes decisions on AI suggestions to the Audit Trail, as the person who decided.
/// </summary>
internal sealed class AISuggestionAuditTrailObserver : IAISuggestionObserver
{
    private readonly IAuditTrailManager _auditTrailManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AISuggestionAuditTrailObserver(IAuditTrailManager auditTrailManager, IHttpContextAccessor httpContextAccessor)
    {
        _auditTrailManager = auditTrailManager;
        _httpContextAccessor = httpContextAccessor;
    }

    public Task OnSuggestedAsync(AISuggestion suggestion, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task OnDecidedAsync(AISuggestion suggestion, AISuggestionStatus previous, CancellationToken cancellationToken = default)
    {
        // The person who decided; their name when they decided in this request.
        var user = _httpContextAccessor.HttpContext?.User;
        var userId = suggestion.DecidedByUserId ?? user?.FindFirstValue(ClaimTypes.NameIdentifier);
        var userName = user?.FindFirstValue(ClaimTypes.NameIdentifier) == userId ? user?.Identity?.Name ?? userId : userId;

        return _auditTrailManager.RecordEventAsync(new AuditTrailContext<AISuggestionAuditData>(
            AISuggestionsAuditTrailEvents.Decided,
            AISuggestionsAuditTrailEvents.CategoryName,
            suggestion.ItemId,
            userId,
            userName,
            new AISuggestionAuditData
            {
                Kind = suggestion.Kind,
                Subject = suggestion.Subject.ToString(),
                From = previous.ToString(),
                To = suggestion.Status.ToString(),
                Model = suggestion.Model,
                RequestedBy = suggestion.UserId,
            }));
    }
}

/// <summary>
/// Records decisions on AI suggestions in the Audit Trail when it is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, AISuggestionsAuditTrailEvents>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAISuggestionObserver, AISuggestionAuditTrailObserver>());
    }
}
