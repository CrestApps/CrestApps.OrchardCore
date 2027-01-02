using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Services;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Drivers;

/// <summary>
/// Renders and reads the form that uploads a registry file.
/// </summary>
public sealed class RegistryFileUploadDisplayDriver : DisplayDriver<RegistryFileUploadViewModel>
{
    private static readonly LocalizationSource _registrySource = LocalizationSource.Create<RegistryFileUploadDisplayDriver>("Registry file");

    private const int AreaCodeLength = 3;
    private static readonly char[] _separators = [',', ';', ' ', '\r', '\n', '\t'];

    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RegistryFileUploadDisplayDriver"/> class.
    /// </summary>
    /// <param name="localClock">The reader's clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RegistryFileUploadDisplayDriver(
        ILocalClock localClock,
        IStringLocalizer<RegistryFileUploadDisplayDriver> stringLocalizer)
    {
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Reads area codes typed with commas or spaces between them.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The area codes.</returns>
    public static string[] ReadAreaCodes(string text)
        => [.. (text ?? string.Empty).Split(_separators, StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal)];

    /// <inheritdoc/>
    public override IDisplayResult Edit(RegistryFileUploadViewModel model, BuildEditorContext context)
        => Initialize<RegistryFileUploadViewModel>("RegistryFileUpload_Edit", async viewModel =>
        {
            viewModel.Country = model.Country;
            viewModel.Kind = model.Kind;
            viewModel.DownloadedOn = model.DownloadedOn ?? await GetTodayAsync();
            viewModel.AreaCodes = model.AreaCodes;
            viewModel.ExpectedRecords = model.ExpectedRecords;
            viewModel.Countries =
            [
                new(S["United States"], "US"),
                new(S["Canada"], "CA"),
            ];
        }).Location(location => location.Zone("Content", "1").Card(_registrySource, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(RegistryFileUploadViewModel model, UpdateEditorContext context)
    {
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var state = context.Updater.ModelState;

        if (model.Country is not ("US" or "CA"))
        {
            state.AddModelError(Prefix, nameof(model.Country), S["Choose the registry the file is from."]);
        }

        if (model.DownloadedOn is null)
        {
            state.AddModelError(Prefix, nameof(model.DownloadedOn), S["Enter the day you downloaded the file."]);
        }
        else if (model.DownloadedOn > await GetTodayAsync())
        {
            state.AddModelError(Prefix, nameof(model.DownloadedOn), S["The day you downloaded the file can't be in the future."]);
        }

        if (model.Kind == RegistryFileKind.Full && ReadAreaCodes(model.AreaCodes).Any(code => code.Length != AreaCodeLength || !code.All(char.IsAsciiDigit) || code[0] < '2'))
        {
            state.AddModelError(Prefix, nameof(model.AreaCodes), S["Enter area codes of three digits, with a comma between them."]);
        }

        if (model.ExpectedRecords < 0)
        {
            state.AddModelError(Prefix, nameof(model.ExpectedRecords), S["The number of records can't be less than zero."]);
        }

        if (model.File is null || (model.File.Length == 0 && model.Kind == RegistryFileKind.Full))
        {
            state.AddModelError(Prefix, nameof(model.File), S["Choose the file you downloaded."]);
        }

        return Edit(model, context);
    }

    private async Task<DateOnly> GetTodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
}
