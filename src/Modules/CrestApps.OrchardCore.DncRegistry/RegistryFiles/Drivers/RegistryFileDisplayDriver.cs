using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Drivers;

/// <summary>
/// Renders a registry file as a row of the list.
/// </summary>
public sealed class RegistryFileDisplayDriver : DisplayDriver<RegistryFile>
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RegistryFileDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RegistryFileDisplayDriver(IStringLocalizer<RegistryFileDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(RegistryFile file, BuildDisplayContext context)
        => CombineAsync(
            Initialize<RegistryFileViewModel>("RegistryFileName_SummaryAdmin", model => Fill(model, file))
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            Initialize<RegistryFileViewModel>("RegistryFileStatus_SummaryAdmin", model => Fill(model, file))
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:1"),
            Initialize<RegistryFileViewModel>("RegistryFileMeta_SummaryAdmin", model => Fill(model, file))
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:20")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Dates:1"),
            Initialize<RegistryFileViewModel>("RegistryFileProblem_SummaryAdmin", model => Fill(model, file))
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:10")
                .RenderWhen(() => Task.FromResult(file.Problem != RegistryFileProblem.None)));

    private void Fill(RegistryFileViewModel model, RegistryFile file)
    {
        model.File = file;
        model.Problem = Describe(file);
    }

    private string Describe(RegistryFile file)
        => file.Problem switch
        {
            RegistryFileProblem.FileMissing => S["The uploaded file is gone. Upload it again."],
            RegistryFileProblem.Empty => S["There is no number in this file. Download it again."],
            RegistryFileProblem.UnreadableLine => S["Line {0} isn't a telephone number, or is cut off. None of the file was used. Download it again.", file.ProblemLine],
            RegistryFileProblem.WrongCount => S["The file holds {0} records, not {1}. None of it was used. Download it again.", file.Records, file.ExpectedRecords],
            RegistryFileProblem.NoFullFile => S["There is no full file for these changes yet. Upload the full file first."],
            RegistryFileProblem.OutOfOrder => S["A newer file is already in use, so this one was not."],
            RegistryFileProblem.Error => S["Reading this file stopped on an error. It is tried again in a few minutes."],
            _ => null,
        };
}
