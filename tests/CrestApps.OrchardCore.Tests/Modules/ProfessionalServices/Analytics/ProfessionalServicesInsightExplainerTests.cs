using System.Security.Claims;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Security;

namespace CrestApps.OrchardCore.Tests.Modules.ProfessionalServices.Analytics;

/// <summary>
/// "Explain with AI" is offered on a card only to a person who may ask for AI suggestions.
/// </summary>
public sealed class ProfessionalServicesInsightExplainerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IsAvailableAsync_FollowsTheRightToAskForSuggestions(bool mayAsk)
    {
        // Arrange
        var kind = new Mock<IAISuggestionKind>();
        kind.SetupGet(value => value.Name).Returns(ProfessionalServicesInsightExplanationKind.KindName);
        var suggestions = new Mock<IAISuggestionService>();
        suggestions.Setup(value => value.IsAvailableAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(value => value.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                mayAsk && requirements.OfType<PermissionRequirement>().All(requirement => requirement.Permission.Name == AISuggestionsPermissions.RequestAISuggestions.Name)
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());
        await using var services = new ServiceCollection()
            .AddSingleton(kind.Object)
            .AddSingleton(suggestions.Object)
            .BuildServiceProvider();
        var explainer = new ProfessionalServicesInsightExplainer(authorization.Object, services.GetServices<IAISuggestionKind>(), suggestions: services.GetService<IAISuggestionService>());

        // Act
        var available = await explainer.IsAvailableAsync(TestSecurity.User("pat"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(mayAsk, available);
    }
}
