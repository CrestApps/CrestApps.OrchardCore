using System.Security.Claims;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

/// <summary>
/// Whether a card offers an AI explanation: AI Suggestions is on, a model is set up and the person may ask for suggestions.
/// Asked once per request. Without all of them, the cards show their reasons as they are.
/// </summary>
internal sealed class ProfessionalServicesInsightExplainer
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IAuthorizationService _authorizationService;
    private bool? _available;

    public ProfessionalServicesInsightExplainer(IAuthorizationService authorizationService, IServiceProvider serviceProvider)
    {
        _authorizationService = authorizationService;
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Whether a person may ask for an explanation of the cards they may change.
    /// </summary>
    public async Task<bool> IsAvailableAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => _available ??= _serviceProvider.GetServices<IAISuggestionKind>().Any(kind => kind.Name == ProfessionalServicesInsightExplanationKind.KindName)
            && _serviceProvider.GetService<IAISuggestionService>() is { } suggestions
            && await _authorizationService.AuthorizeAsync(user, AISuggestionsPermissions.RequestAISuggestions)
            && await suggestions.IsAvailableAsync(cancellationToken);
}
