using System.Security.Claims;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.AspNetCore.Http;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.AI.Suggestions.AuditTrail;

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
