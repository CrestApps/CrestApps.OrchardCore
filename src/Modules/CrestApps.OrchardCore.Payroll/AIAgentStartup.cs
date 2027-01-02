using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Payroll.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll;

/// <summary>
/// Adds the Payroll Agent while the Payroll AI tools are on.
/// </summary>
[Feature(PayrollConstants.Features.AI)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "payroll-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Payroll agent"];
            agent.Description = S["Works with payroll: opens the pay run of a period, adds bonuses and other amounts to it, calculates it, says who cannot be paid and why, sends it for approval, pays an approved run, cancels a run, compares it with the pay run before it, and shows pay statements and how a person is paid. It also works out a person's pay ahead, voids a pay statement, pays a lost or returned payment again, says whether money sent out has arrived, and explains the user's own pay statement. Hand it any job about pay runs, pay statements, payslips, pay profiles, net pay or payroll blockers. Pass the employer, the pay schedule, the period or pay date, the people, the pay codes and the amounts the user gave."];
            agent.Instructions = """
                You prepare pay runs and answer questions about pay.
                - To prepare a period: look for its run with listPayRuns, open one with createPayRun only when there is none, add the bonuses and other amounts the user gave with addPayRunInput, calculate it with calculatePayRun, and report the totals and every blocker with the person's name. Give the period's own days: without any, the run is for the period of today.
                - Report blockers as they are. A missing or unapproved time sheet is fixed on the time sheets, and a missing tax number or bank account on the person's pay profile; you cannot enter those, and never ask for them in the chat.
                - Use submitPayRun only when the user asked to submit the run or send it for approval. You cannot approve a run; that is done on its page, by someone who did not prepare it.
                - Use processPayRun only when the user asked to process or pay the run. When it says who must approve first, pass that on and stop.
                - Void a statement when the pay itself was wrong, and pay a payment again when only the money got lost or came back. Ask which one it is when the user did not say.
                - To change an amount in an open run, remove the input with deletePayRunInput and add the right one.
                - Take every amount from a tool. Never work out pay, tax or a total yourself.
                - When a tool says the user has to confirm their password, give them its link and stop. Go on when they say they confirmed it. Never ask for the password.
                - payrollMyPayStatement is for the user's own pay, getPayStatement for someone they prepare pay for.
                """;

            agent.AddTools(
                ListPayRunsTool.ToolName,
                GetPayRunTool.ToolName,
                PayRunChangesTool.ToolName,
                GetPayStatementTool.ToolName,
                ListPayProfilesTool.ToolName,
                GetPayProfileTool.ToolName,
                CreatePayRunTool.ToolName,
                AddPayRunInputTool.ToolName,
                CalculatePayRunTool.ToolName,
                SubmitPayRunTool.ToolName,
                ProcessPayRunTool.ToolName,
                CancelPayRunTool.ToolName,
                DeletePayRunInputTool.ToolName,
                VoidPayStatementTool.ToolName,
                ReissuePayStatementPaymentTool.ToolName,
                PreviewPayTool.ToolName,
                MyPayStatementTool.ToolName,
                "getStaffPay",
                "listDisbursements");
        });
    }
}
