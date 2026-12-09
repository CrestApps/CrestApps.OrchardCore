using CrestApps.Core.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Transactions.AI;

/// <summary>
/// Registers the signed-in person's own transaction tools (their statement, the link to pay one of theirs, and their
/// receipts) and two staff tools (a payment's receipt, and pausing one transaction's reminders) when Transactions and the
/// Orchard Core AI Agent feature are on. None asks for approval: they read, return a link where the person pays, or
/// flip a switch that is turned back at once.
/// </summary>
[Feature(TransactionsConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyTransactionsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyTransactionsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyTransactionsAIToolsStartup(IStringLocalizer<MyTransactionsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetMyStatementTool>(GetMyStatementTool.TheName)
            .WithTitle(S["Get My Statement"])
            .WithDescription(S["Shows the signed-in person what they owe and paid, with due dates, pay links and receipts."])
            .WithCategory(S["Payments"])
            .Selectable();

        services.AddCoreAITool<PayMyTransactionTool>(PayMyTransactionTool.TheName)
            .WithTitle(S["Pay My Transaction"])
            .WithDescription(S["Returns the link where the signed-in person pays one of their own outstanding transactions."])
            .WithCategory(S["Payments"])
            .Selectable();

        services.AddCoreAITool<GetMyPaymentReceiptTool>(GetMyPaymentReceiptTool.TheName)
            .WithTitle(S["Get My Payment Receipt"])
            .WithDescription(S["Reads one of the signed-in person's own payment receipts."])
            .WithCategory(S["Payments"])
            .Selectable();

        services.AddCoreAITool<GetPaymentReceiptTool>(GetPaymentReceiptTool.TheName)
            .WithTitle(S["Get Payment Receipt"])
            .WithDescription(S["Reads a payment's receipt: number, amount, method and date."])
            .WithCategory(S["Payments"])
            .Selectable();

        services.AddCoreAITool<SetTransactionRemindersPausedTool>(SetTransactionRemindersPausedTool.TheName)
            .WithTitle(S["Set Transaction Reminders Paused"])
            .WithDescription(S["Pauses or resumes the scheduled reminders of one transaction."])
            .WithCategory(S["Payments"])
            .Selectable();
    }
}
