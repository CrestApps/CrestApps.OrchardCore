using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using OrchardCore.Entities;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Recipes;

/// <summary>
/// Sets the authorization texts and settings from a <c>PaymentAuthorizationSettings</c> recipe step. What the step leaves
/// out stays as it is, a text that differs becomes a new version, and running the step twice changes nothing.
/// </summary>
/// <remarks>
/// <code>
/// { "name": "PaymentAuthorizationSettings", "RetentionYears": 2, "Templates": [ { "Rail": "BankDebit", "Text": "..." } ] }
/// </code>
/// </remarks>
internal sealed class PaymentAuthorizationSettingsStep : NamedRecipeStepHandler
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ISiteService _siteService;
    private readonly IPaymentAuthorizationTextService _texts;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationSettingsStep"/> class.
    /// </summary>
    /// <param name="siteService">Holds the settings.</param>
    /// <param name="texts">Checks and versions the texts.</param>
    public PaymentAuthorizationSettingsStep(
        ISiteService siteService,
        IPaymentAuthorizationTextService texts)
        : base(PaymentAuthorizationsConstants.SettingsRecipeStep)
    {
        _siteService = siteService;
        _texts = texts;
    }

    /// <inheritdoc/>
    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        StepModel model;

        try
        {
            model = context.Step.Deserialize<StepModel>(_jsonOptions);
        }
        catch (JsonException)
        {
            context.Errors.Add($"{PaymentAuthorizationsConstants.SettingsRecipeStep}: the step could not be read.");

            return;
        }

        var site = await _siteService.LoadSiteSettingsAsync();
        var settings = site.GetOrCreate<PaymentAuthorizationSettings>();

        if (model.RetentionYears is { } years)
        {
            if (years is < 1 or > PaymentAuthorizationSettings.MaxRetentionYears)
            {
                context.Errors.Add($"{PaymentAuthorizationsConstants.SettingsRecipeStep}: RetentionYears must be from 1 to {PaymentAuthorizationSettings.MaxRetentionYears}.");

                return;
            }

            settings.RetentionYears = years;
        }

        foreach (var template in model.Templates ?? [])
        {
            if (string.IsNullOrWhiteSpace(template?.Rail))
            {
                context.Errors.Add($"{PaymentAuthorizationsConstants.SettingsRecipeStep}: a template needs a Rail.");

                return;
            }

            if (!_texts.TryValidate(template.Text, out var error))
            {
                context.Errors.Add($"{PaymentAuthorizationsConstants.SettingsRecipeStep}: the text of the rail '{template.Rail}' can't be used. {error}");

                return;
            }

            _texts.SetTemplate(settings, template.Rail.Trim(), template.Text);
        }

        settings.CompanyName = Read(context.Step, nameof(StepModel.CompanyName), model.CompanyName, settings.CompanyName);
        settings.RevocationInstructions = Read(context.Step, nameof(StepModel.RevocationInstructions), model.RevocationInstructions, settings.RevocationInstructions);

        site.Put(settings);
        await _siteService.UpdateSiteSettingsAsync(site);
    }

    // An empty value clears the setting; a member the step doesn't have leaves it alone.
    private static string Read(JsonObject step, string name, string value, string current)
        => step.Any(member => string.Equals(member.Key, name, StringComparison.OrdinalIgnoreCase))
            ? (string.IsNullOrWhiteSpace(value) ? null : value.Trim())
            : current;

    private sealed class StepModel
    {
        public int? RetentionYears { get; set; }

        public string CompanyName { get; set; }

        public string RevocationInstructions { get; set; }

        public TemplateModel[] Templates { get; set; }
    }

    private sealed class TemplateModel
    {
        public string Rail { get; set; }

        public string Text { get; set; }
    }
}
