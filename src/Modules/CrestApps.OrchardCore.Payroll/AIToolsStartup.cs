using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Payroll.AI;
using CrestApps.OrchardCore.Payroll.AI.Access;
using CrestApps.OrchardCore.Users.Core.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Adds the Payroll AI tools: a person's own pay statement explained, and the pay runs, statements and profiles of the
/// employers a person works for, from opening a run to paying it. A tool that shows or moves pay asks for the person's
/// password first. They need the Orchard Core AI Agent feature.
/// </summary>
[Feature(PayrollConstants.Features.AI)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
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
        services.AddScoped<PayrollAIRecords>();

        services.AddCoreAITool<MyPayStatementTool>(MyPayStatementTool.ToolName)
            .WithTitle(S["Explain my pay statement"])
            .WithDescription(S["Explains the user's own pay statement and what changed since the pay before it, once they confirmed their password."])
            .WithCategory(S["Payroll"])
            .AsRead()
            .RequirePolicy<ConfirmPasswordPolicy<ViewOwnPayPolicy>>()
            .Selectable();

        services.AddCoreAITool<PayRunChangesTool>(PayRunChangesTool.ToolName)
            .WithTitle(S["What changed since the last pay run"])
            .WithDescription(S["Compares a pay run with the run before it, for the employers the user may see, once they confirmed their password."])
            .WithCategory(S["Payroll"])
            .AsRead()
            .RequirePolicy<ConfirmPasswordPolicy<ViewPayRunPolicy>>()
            .Selectable();

        services.AddCoreAITool<ListPayRunsTool>(ListPayRunsTool.ToolName)
            .WithTitle(S["List pay runs"])
            .WithDescription(S["Lists the pay runs of the employers the user may see, with how far each one is and no amounts."])
            .WithCategory(S["Payroll"])
            .AsRead()
            .RequirePolicy<ListPayRunsPolicy>()
            .Selectable();

        services.AddCoreAITool<GetPayRunTool>(GetPayRunTool.ToolName)
            .WithTitle(S["Show a pay run"])
            .WithDescription(S["Shows a pay run with its totals, what blocks it, its inputs and what each person gets, once the user confirmed their password."])
            .WithCategory(S["Payroll"])
            .AsRead()
            .RequirePolicy<ConfirmPasswordPolicy<ViewPayRunPolicy>>()
            .Selectable();

        services.AddCoreAITool<GetPayStatementTool>(GetPayStatementTool.ToolName)
            .WithTitle(S["Show a pay statement"])
            .WithDescription(S["Shows one person's pay statement line by line, without tax numbers or bank accounts, once the user confirmed their password."])
            .WithCategory(S["Payroll"])
            .AsRead()
            .RequirePolicy<ConfirmPasswordPolicy<ViewPayStatementPolicy>>()
            .Selectable();

        services.AddCoreAITool<ListPayProfilesTool>(ListPayProfilesTool.ToolName)
            .WithTitle(S["List pay profiles"])
            .WithDescription(S["Lists the people paid through payroll and what each profile still misses, once the user confirmed their password."])
            .WithCategory(S["Payroll"])
            .AsRead()
            .RequirePolicy<ConfirmPasswordPolicy<ViewPayProfilesPolicy>>()
            .Selectable();

        services.AddCoreAITool<GetPayProfileTool>(GetPayProfileTool.ToolName)
            .WithTitle(S["Show a pay profile"])
            .WithDescription(S["Shows how one person is paid, without tax numbers or bank accounts, once the user confirmed their password."])
            .WithCategory(S["Payroll"])
            .AsRead()
            .RequirePolicy<ConfirmPasswordPolicy<ViewPayProfilesPolicy>>()
            .Selectable();

        services.AddCoreAITool<CreatePayRunTool>(CreatePayRunTool.ToolName)
            .WithTitle(S["Open a pay run"])
            .WithDescription(S["Opens a draft pay run for a pay schedule or for some people, for the employers whose pay the user prepares."])
            .WithCategory(S["Payroll"])
            .AsWrite()
            .RequirePolicy<CreatePayRunPolicy>()
            .Selectable();

        services.AddCoreAITool<AddPayRunInputTool>(AddPayRunInputTool.ToolName)
            .WithTitle(S["Add a pay run input"])
            .WithDescription(S["Adds hours or an amount for one person to an open pay run, such as a bonus. Nobody adds their own, unless the settings allow it."])
            .WithCategory(S["Payroll"])
            .AsWrite()
            .RequirePolicy<AddPayRunInputPolicy>()
            .Selectable();

        services.AddCoreAITool<CalculatePayRunTool>(CalculatePayRunTool.ToolName)
            .WithTitle(S["Calculate a pay run"])
            .WithDescription(S["Calculates a pay run and shows its totals and what blocks it, once the user confirmed their password. It pays nobody."])
            .WithCategory(S["Payroll"])
            .AsWrite()
            .RequirePolicy<ConfirmPasswordPolicy<PreparePayRunPolicy>>()
            .Selectable();

        services.AddCoreAITool<SubmitPayRunTool>(SubmitPayRunTool.ToolName)
            .WithTitle(S["Submit a pay run"])
            .WithDescription(S["Sends a calculated pay run with no blocker to the people who approve it. It pays nobody."])
            .WithCategory(S["Payroll"])
            .AsWrite()
            .RequirePolicy<PreparePayRunPolicy>()
            .Selectable();

        services.AddCoreAITool<ProcessPayRunTool>(ProcessPayRunTool.ToolName)
            .WithTitle(S["Process a pay run"])
            .WithDescription(S["Pays an approved pay run, or what is left of one, once the user confirmed their password and the payment."])
            .WithCategory(S["Payroll"])
            .AsExternal()
            .RequirePolicy<ConfirmPasswordPolicy<ProcessPayRunPolicy>>()
            .Selectable();

        services.AddCoreAITool<CancelPayRunTool>(CancelPayRunTool.ToolName)
            .WithTitle(S["Cancel a pay run"])
            .WithDescription(S["Cancels a pay run that was not processed, once the user confirmed their password and the cancellation."])
            .WithCategory(S["Payroll"])
            .AsDestructive()
            .RequirePolicy<ConfirmPasswordPolicy<PreparePayRunPolicy>>()
            .Selectable();

        services.AddCoreAITool<DeletePayRunInputTool>(DeletePayRunInputTool.ToolName)
            .WithTitle(S["Remove a pay run input"])
            .WithDescription(S["Removes hours or an amount entered for one person from an open pay run. Nobody removes their own, unless the settings allow it."])
            .WithCategory(S["Payroll"])
            .AsDestructive()
            .RequirePolicy<ConfirmPasswordPolicy<DeletePayRunInputPolicy>>()
            .Selectable();

        services.AddCoreAITool<VoidPayStatementTool>(VoidPayStatementTool.ToolName)
            .WithTitle(S["Void a pay statement"])
            .WithDescription(S["Voids one person's final pay statement and stops the payments that did not go out, once the user confirmed it."])
            .WithCategory(S["Payroll"])
            .AsDestructive()
            .RequirePolicy<ConfirmPasswordPolicy<VoidPayStatementPolicy>>()
            .Selectable();

        services.AddCoreAITool<ReissuePayStatementPaymentTool>(ReissuePayStatementPaymentTool.ToolName)
            .WithTitle(S["Pay a payment again"])
            .WithDescription(S["Stops a payment of a final pay statement, such as a lost check, and pays it again, once the user confirmed it."])
            .WithCategory(S["Payroll"])
            .AsExternal()
            .RequirePolicy<ConfirmPasswordPolicy<VoidPayStatementPolicy>>()
            .Selectable();

        services.AddCoreAITool<PreviewPayTool>(PreviewPayTool.ToolName)
            .WithTitle(S["Preview a person's pay"])
            .WithDescription(S["Works out what one person would be paid for a period, without keeping anything, once the user confirmed their password."])
            .WithCategory(S["Payroll"])
            .AsRead()
            .RequirePolicy<ConfirmPasswordPolicy<ViewPayProfilesPolicy>>()
            .Selectable();

        services.AddAIToolCallDescriber<PayRunCallDescriber>(
            ProcessPayRunTool.ToolName,
            CancelPayRunTool.ToolName,
            DeletePayRunInputTool.ToolName,
            VoidPayStatementTool.ToolName,
            ReissuePayStatementPaymentTool.ToolName);
    }
}
