using System.Text.Json.Nodes;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using OrchardCore.Deployment;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Deployments;

/// <summary>
/// Writes the authorization texts and settings into a <c>PaymentAuthorizationSettings</c> recipe step. The versions stay
/// behind: each site counts the versions of its own texts.
/// </summary>
internal sealed class PaymentAuthorizationSettingsDeploymentSource : DeploymentSourceBase<PaymentAuthorizationSettingsDeploymentStep>
{
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationSettingsDeploymentSource"/> class.
    /// </summary>
    /// <param name="siteService">Holds the settings.</param>
    public PaymentAuthorizationSettingsDeploymentSource(ISiteService siteService)
    {
        _siteService = siteService;
    }

    /// <inheritdoc/>
    protected override async Task ProcessAsync(PaymentAuthorizationSettingsDeploymentStep step, DeploymentPlanResult result)
    {
        var settings = await _siteService.GetSettingsAsync<PaymentAuthorizationSettings>();
        var templates = new JsonArray();

        foreach (var (rail, template) in settings.Templates ?? new Dictionary<string, PaymentAuthorizationTemplate>())
        {
            templates.Add(new JsonObject
            {
                ["Rail"] = rail,
                ["Text"] = template?.Text,
            });
        }

        result.Steps.Add(new JsonObject
        {
            ["name"] = PaymentAuthorizationsConstants.SettingsRecipeStep,
            [nameof(PaymentAuthorizationSettings.RetentionYears)] = settings.RetentionYears,
            [nameof(PaymentAuthorizationSettings.CompanyName)] = settings.CompanyName,
            [nameof(PaymentAuthorizationSettings.RevocationInstructions)] = settings.RevocationInstructions,
            [nameof(PaymentAuthorizationSettings.Templates)] = templates,
        });
    }
}
