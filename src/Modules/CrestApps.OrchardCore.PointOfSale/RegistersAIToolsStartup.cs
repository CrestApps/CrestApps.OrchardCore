using CrestApps.Core.AI;
using CrestApps.OrchardCore.PointOfSale.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PointOfSale;

/// <summary>
/// Registers the register and till tools when the Point of Sale and AI features are on: <c>saveRegister</c> under
/// <c>ManageRegisters</c> as the Registers page (the <c>posRegister</c> kind names it as its save tool), and the till's
/// own work under <c>SellAtRegister</c>, at a register the caller may sell at, as the web register and the till app do:
/// opening a shift, recording cash put in or taken out, closing a shift (it can't be opened again, so it asks for
/// approval), emailing a receipt (it sends an email, so it asks) and refunding a sale (it moves money, so it asks).
/// </summary>
[Feature(PosConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class RegistersAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RegistersAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RegistersAIToolsStartup(IStringLocalizer<RegistersAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SaveRegisterTool>(SaveRegisterTool.TheName)
            .WithTitle(S["Save Register"])
            .WithDescription(S["Adds a point of sale register or changes one: name, store location, currency, on or off, the store address that taxes its sales, the roles that may sell at it and its department keys."])
            .WithCategory(S["Point of Sale"])
            .Selectable();

        services.AddCoreAITool<OpenRegisterShiftTool>(OpenRegisterShiftTool.TheName)
            .WithTitle(S["Open Register Shift"])
            .WithDescription(S["Opens a shift at a register you may sell at, with the cash put in its drawer."])
            .WithCategory(S["Point of Sale"])
            .Selectable();

        services.AddCoreAITool<CloseRegisterShiftTool>(CloseRegisterShiftTool.TheName)
            .WithTitle(S["Close Register Shift"])
            .WithDescription(S["Closes a register's open shift with the cash counted in its drawer and a note. A closed shift can't be opened again."])
            .WithCategory(S["Point of Sale"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<RecordRegisterCashMovementTool>(RecordRegisterCashMovementTool.TheName)
            .WithTitle(S["Record Register Cash Movement"])
            .WithDescription(S["Records cash put into or taken out of a register's open till, with a reason."])
            .WithCategory(S["Point of Sale"])
            .Selectable();

        services.AddCoreAITool<EmailPosReceiptTool>(EmailPosReceiptTool.TheName)
            .WithTitle(S["Email POS Receipt"])
            .WithDescription(S["Emails a register sale's receipt to the address the buyer gave."])
            .WithCategory(S["Point of Sale"])
            .AsExternal()
            .Selectable();

        services.AddCoreAITool<RefundPosSaleTool>(RefundPosSaleTool.TheName)
            .WithTitle(S["Refund POS Sale"])
            .WithDescription(S["Refunds a paid sale at a register with an open shift, card first, giving the rest back in cash from the drawer. A refund can't be undone."])
            .WithCategory(S["Point of Sale"])
            .AsExternal()
            .Selectable();
    }
}
