using System.Security.Claims;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

/// <summary>
/// Whether a card offers an AI explanation: AI Suggestions is on, a model is set up and the person may ask for suggestions.
/// Asked once per request. Without all of them, the cards show their reasons as they are.
/// </summary>
internal sealed class ProfessionalServicesInsightExplainer
{
    private readonly IEnumerable<IAISuggestionKind> _kinds;
    private readonly IAISuggestionService _suggestions;
    private readonly IAuthorizationService _authorizationService;
    private bool? _available;

    public ProfessionalServicesInsightExplainer(
        IAuthorizationService authorizationService,
        IEnumerable<IAISuggestionKind> kinds,
        IAISuggestionService suggestions = null)
    {
        _authorizationService = authorizationService;
        _kinds = kinds;
        _suggestions = suggestions;
    }

    /// <summary>
    /// Whether a person may ask for an explanation of the cards they may change.
    /// </summary>
    public async Task<bool> IsAvailableAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => _available ??= _kinds.Any(kind => kind.Name == ProfessionalServicesInsightExplanationKind.KindName)
            && _suggestions is not null
            && await _authorizationService.AuthorizeAsync(user, AISuggestionsPermissions.RequestAISuggestions)
            && await _suggestions.IsAvailableAsync(cancellationToken);
}
