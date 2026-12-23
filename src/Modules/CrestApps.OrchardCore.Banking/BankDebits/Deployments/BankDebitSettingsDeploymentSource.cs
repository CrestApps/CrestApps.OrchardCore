using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using OrchardCore.Deployment;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Banking.BankDebits.Deployments;

/// <summary>
/// Writes the BankDebitSettings recipe step.
/// </summary>
internal sealed class BankDebitSettingsDeploymentSource : DeploymentSourceBase<BankDebitSettingsDeploymentStep>
{
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitSettingsDeploymentSource"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    public BankDebitSettingsDeploymentSource(ISiteService siteService)
    {
        _siteService = siteService;
    }

    /// <inheritdoc />
    protected override async Task ProcessAsync(BankDebitSettingsDeploymentStep step, DeploymentPlanResult result)
    {
        var settings = await _siteService.GetSettingsAsync<BankDebitSettings>();

        result.Steps.Add(new JsonObject
        {
            ["name"] = BankDebitsConstants.SettingsRecipeStep,
            [nameof(BankDebitSettings.ClearingDays)] = settings.ClearingDays,
            [nameof(BankDebitSettings.MaxRepresentments)] = settings.MaxRepresentments,
            [nameof(BankDebitSettings.RepresentmentDelayDays)] = settings.RepresentmentDelayDays,
            [nameof(BankDebitSettings.MaxAmount)] = settings.MaxAmount,
            [nameof(BankDebitSettings.EntryDescription)] = settings.EntryDescription,
            [nameof(BankDebitSettings.KeepAuthorizationAfterCorrection)] = settings.KeepAuthorizationAfterCorrection,
            [nameof(BankDebitSettings.CheckTries)] = settings.CheckTries,
            [nameof(BankDebitSettings.CheckDays)] = settings.CheckDays,
            [nameof(BankDebitSettings.MaxChecksPerAccount)] = settings.MaxChecksPerAccount,
        });
    }
}
