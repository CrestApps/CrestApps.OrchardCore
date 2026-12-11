using CrestApps.Core.AI;
using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Learning.Commerce.AITools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Commerce;

/// <summary>
/// Registers the course seat AI tools and the Learning Seats Agent when Learning Commerce and the Orchard Core AI Agent
/// feature are on. They act for an admin of the signed-in person's own customer account, as the Learning seats page of
/// the portal does; giving, inviting to and taking back a seat ask for approval.
/// </summary>
[Feature(LearningCommerceConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "learning-seats-agent";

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
        services.AddCoreAITool<ListMyLearningSeatsTool>(ListMyLearningSeatsTool.TheName)
            .WithTitle(S["List My Learning Seats"])
            .WithDescription(S["For an account admin in the customer portal: the account's seat pools, seats left, who holds each seat and their progress, and members without a seat."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<GiveLearningSeatTool>(GiveLearningSeatTool.TheName)
            .WithTitle(S["Give Learning Seat"])
            .WithDescription(S["Gives a course seat to a member of the account, which enrolls them."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<InviteToLearningSeatTool>(InviteToLearningSeatTool.TheName)
            .WithTitle(S["Invite to Learning Seat"])
            .WithDescription(S["Invites someone by e-mail to the account with a held course seat."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsExternal()
            .RequireApproval();

        services.AddCoreAITool<TakeBackLearningSeatTool>(TakeBackLearningSeatTool.TheName)
            .WithTitle(S["Take Back Learning Seat"])
            .WithDescription(S["Takes a course seat back; the holder's seat enrollment ends and the seat is free again."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsDestructive();

        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Learning Seats Agent"];
            agent.Description = S["Works with the course seats a customer account bought, for an admin of the signed-in person's own account in the customer portal: lists the seat pools with the seats left, who holds each seat and their progress, and members without a seat; gives a seat to a member, invites someone by e-mail with a held seat, and takes a seat back. Hand it any question an account admin asks about their team's course seats. Pass the course or pool and the person."];
            agent.Instructions = """
                You manage the course seats of the signed-in person's own customer account. You never see or change another account.
                - Use listMyLearningSeats first: it lists each seat pool (its poolId and course), the seats left, each seat's holder or invited e-mail with their progress, and the members without a seat.
                - giveLearningSeat gives a seat of a pool to a member of the account, which enrolls them. Someone who is not a member is invited with inviteToLearningSeat, by e-mail; the seat is held until they accept.
                - takeBackLearningSeat takes a seat back: the holder's seat enrollment ends and the seat is free again.
                - When a tool refuses (no seats left, not a member, not an admin), say so in plain words. Never claim a change a tool did not make.
                - Times come back in the user's time zone; give them as they are.
                """;

            agent.AddTools(
                ListMyLearningSeatsTool.TheName,
                GiveLearningSeatTool.TheName,
                InviteToLearningSeatTool.TheName,
                TakeBackLearningSeatTool.TheName);
        });
    }
}
