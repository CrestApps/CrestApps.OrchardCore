using System.Text.Json;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using OrchardCore.Entities;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Banking.BankDebits.Recipes;

/// <summary>
/// Imports the settings of bank debits. A member the step doesn't have leaves the setting alone.
/// </summary>
internal sealed class BankDebitSettingsRecipeStep : NamedRecipeStepHandler
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitSettingsRecipeStep"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    public BankDebitSettingsRecipeStep(ISiteService siteService)
        : base(BankDebitsConstants.SettingsRecipeStep)
    {
        _siteService = siteService;
    }

    /// <inheritdoc />
    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        StepModel model;

        try
        {
            model = context.Step.Deserialize<StepModel>(_jsonOptions);
        }
        catch (JsonException)
        {
            context.Errors.Add($"{BankDebitsConstants.SettingsRecipeStep}: the step could not be read.");

            return;
        }

        if (model.EntryDescription is not null && !BankDebitSettings.IsEntryDescription(model.EntryDescription))
        {
            context.Errors.Add($"{BankDebitsConstants.SettingsRecipeStep}: EntryDescription must have at most {BankDebitSettings.MaxEntryDescriptionLength} letters, digits and spaces, and no meaning of its own in the Nacha rules.");

            return;
        }

        // Zero would allow no debit at all, and reading it as no limit would take away what protects payers.
        if (model.MaxAmount <= 0)
        {
            context.Errors.Add($"{BankDebitsConstants.SettingsRecipeStep}: MaxAmount must be more than zero, or null for no limit.");

            return;
        }

        var site = await _siteService.LoadSiteSettingsAsync();
        var settings = site.GetOrCreate<BankDebitSettings>();

        settings.ClearingDays = model.ClearingDays ?? settings.ClearingDays;
        settings.MaxRepresentments = model.MaxRepresentments ?? settings.MaxRepresentments;
        settings.RepresentmentDelayDays = model.RepresentmentDelayDays ?? settings.RepresentmentDelayDays;
        settings.EntryDescription = model.EntryDescription ?? settings.EntryDescription;
        settings.KeepAuthorizationAfterCorrection = model.KeepAuthorizationAfterCorrection ?? settings.KeepAuthorizationAfterCorrection;
        settings.CheckTries = model.CheckTries ?? settings.CheckTries;
        settings.CheckDays = model.CheckDays ?? settings.CheckDays;
        settings.MaxChecksPerAccount = model.MaxChecksPerAccount ?? settings.MaxChecksPerAccount;

        // Null takes the limit away, so it differs from a step that says nothing about it.
        if (context.Step.Any(member => string.Equals(member.Key, nameof(StepModel.MaxAmount), StringComparison.OrdinalIgnoreCase)))
        {
            settings.MaxAmount = model.MaxAmount;
        }

        // A value outside its range is moved to the nearest one that is allowed.
        site.Put(settings.Normalized());
        await _siteService.UpdateSiteSettingsAsync(site);
    }

    private sealed class StepModel
    {
        public int? ClearingDays { get; set; }

        public int? MaxRepresentments { get; set; }

        public int? RepresentmentDelayDays { get; set; }

        public decimal? MaxAmount { get; set; }

        public string EntryDescription { get; set; }

        public bool? KeepAuthorizationAfterCorrection { get; set; }

        public int? CheckTries { get; set; }

        public int? CheckDays { get; set; }

        public int? MaxChecksPerAccount { get; set; }
    }
}
