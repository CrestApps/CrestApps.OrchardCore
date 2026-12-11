using CrestApps.Core.AI;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Banking.Checks.AI;
using CrestApps.OrchardCore.Banking.Checks.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.Checks;

/// <summary>
/// Adds the check register AI tools when the Orchard Core AI Agent feature is on: the register listed, checks issued,
/// changed while they wait to print, voided, reissued, stopped and cleared, the next check number set, and the
/// <c>checkLayout</c> record kind, written by replaying the check layout editor. No tool prints a check or returns its
/// check line (MICR).
/// </summary>
[Feature(ChecksConstants.Features.Checks)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    /// <summary>
    /// The name of the check layout record kind.
    /// </summary>
    public const string CheckLayoutKind = "checkLayout";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListChecksTool>(ListChecksTool.TheName)
            .WithTitle(S["List Checks"])
            .WithDescription(S["Lists the check register: number, payee, amount, date, status and bank account of each check."])
            .WithCategory(S["Banking"])
            .Selectable();

        services.AddCoreAITool<IssueCheckTool>(IssueCheckTool.TheName)
            .WithTitle(S["Issue Check"])
            .WithDescription(S["Records a check to a payee from one of the business's bank accounts, ready to print, or one written by hand."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsExternal();

        services.AddCoreAITool<UpdateCheckTool>(UpdateCheckTool.TheName)
            .WithTitle(S["Update Check"])
            .WithDescription(S["Changes the payee, address, amount, date or memo of a check that waits to print."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<VoidCheckTool>(VoidCheckTool.TheName)
            .WithTitle(S["Void Check"])
            .WithDescription(S["Voids a check with a reason, on a date. It keeps its number."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<ReissueCheckTool>(ReissueCheckTool.TheName)
            .WithTitle(S["Reissue Check"])
            .WithDescription(S["Replaces a check with a new one for the same payee and amount, with a reason."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<SetCheckClearedTool>(SetCheckClearedTool.TheName)
            .WithTitle(S["Set Check Cleared"])
            .WithDescription(S["Marks a check paid by the bank on a date, or not paid after all."])
            .WithCategory(S["Banking"])
            .Selectable();

        services.AddCoreAITool<StopCheckPaymentTool>(StopCheckPaymentTool.TheName)
            .WithTitle(S["Stop Check Payment"])
            .WithDescription(S["Records a stop payment on a printed check, with a reason."])
            .WithCategory(S["Banking"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<SetNextCheckNumberTool>(SetNextCheckNumberTool.TheName)
            .WithTitle(S["Set Next Check Number"])
            .WithDescription(S["Sets the number the next check of one of the business's bank accounts gets."])
            .WithCategory(S["Banking"])
            .Selectable();

        services.AddAIRecordKind<CheckLayout>(CheckLayoutKind, kind => kind
            .WithTitle(S["Check layout"])
            .WithDescription(S["a check layout: how checks print on blank or pre-printed stock, with the stock and form, the calibration offsets, where each field prints, whether the check line (MICR) prints and its font size, the payer's name and address, and the amount above which a second signature prints. Signature images and the check line font are uploaded or removed on the check layout page only"])
            .WithPermission(ChecksPermissions.ManageCheckLayouts)
            .UseCatalogManager<INamedCatalogManager<CheckLayout>>()
            .WithProjection(DescribeLayout)
            .UseEditorReplay());
    }

    /// <summary>
    /// The allow-listed fields of a check layout: never its signature images or font.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <returns>The fields.</returns>
    internal static object DescribeLayout(CheckLayout layout)
        => new
        {
            id = layout.ItemId,
            name = layout.Name,
            description = layout.Description,
            stock = layout.Stock.ToString(),
            form = layout.Form.ToString(),
            offsetX = layout.OffsetX,
            offsetY = layout.OffsetY,
            printMicr = layout.PrintMicr,
            micrCountry = layout.MicrCountry,
            micrFontSize = layout.MicrFontSize,
            payerName = layout.PayerName,
            payerCity = layout.PayerAddress?.City,
            payerCountry = layout.PayerAddress?.Country,
            secondSignatureAbove = layout.SecondSignatureAbove,
            hasSignature = layout.HasSignature,
            hasSecondSignature = layout.HasSecondSignature,
            hasMicrFont = layout.HasMicrFont,
            fields = (layout.Fields ?? []).Count,
        };
}
