using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Recipes;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Tests.MailingLists;

public sealed class MailingListMembersRecipeStepTests
{
    private static readonly DateTime _leftUtc = new(2026, 11, 20, 9, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(MailingListMemberStatus.Unsubscribed, MailingListMemberStatus.Subscribed)]
    [InlineData(MailingListMemberStatus.Unsubscribed, MailingListMemberStatus.Pending)]
    [InlineData(MailingListMemberStatus.Cleaned, MailingListMemberStatus.Subscribed)]
    [InlineData(MailingListMemberStatus.Pending, MailingListMemberStatus.Subscribed)]
    public async Task ARecipeThatWouldBringBackAMemberThatLeft_KeepsTheMemberAsItIs(MailingListMemberStatus stored, MailingListMemberStatus incoming)
    {
        // Arrange: the member left the list on this site (a pending one waits to confirm a new sign-up after it left),
        // and the recipe, an export of another site, has it active and without the date it left.
        var members = new InMemoryMailingListMemberStore();
        await members.CreateAsync(Member(stored, _leftUtc, MailingListSyncState.Pending), TestContext.Current.CancellationToken);

        // Act
        var context = await RunAsync(members, Member(incoming, unsubscribedUtc: null, MailingListSyncState.Synced));

        // Assert: nothing changed, the date it left and the push still owed included.
        Assert.Empty(context.Errors);
        var member = Assert.Single(members.All);
        Assert.Equal(stored, member.Status);
        Assert.Equal(_leftUtc, member.UnsubscribedUtc);
        Assert.Equal(MailingListSyncState.Pending, member.SyncState);
    }

    [Fact]
    public async Task ARecipe_StillUpdatesAMemberThatDidNotLeave()
    {
        // Arrange
        var members = new InMemoryMailingListMemberStore();
        await members.CreateAsync(Member(MailingListMemberStatus.Subscribed, unsubscribedUtc: null, MailingListSyncState.Pending), TestContext.Current.CancellationToken);

        // Act
        var context = await RunAsync(members, Member(MailingListMemberStatus.Unsubscribed, _leftUtc, MailingListSyncState.Pending));

        // Assert
        Assert.Empty(context.Errors);
        var member = Assert.Single(members.All);
        Assert.Equal(MailingListMemberStatus.Unsubscribed, member.Status);
        Assert.Equal(_leftUtc, member.UnsubscribedUtc);
        Assert.Equal(MailingListSyncState.Synced, member.SyncState);
    }

    private static async Task<RecipeExecutionContext> RunAsync(InMemoryMailingListMemberStore members, MailingListMember entry)
    {
        var lists = new Mock<IMailingListManager>();

        lists.Setup(manager => manager.FindByIdAsync("list1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MailingList { ItemId = "list1", Name = "news", DisplayText = "News" });

        var step = new MailingListMembersRecipeStep(
            members,
            lists.Object,
            NullLogger<MailingListMembersRecipeStep>.Instance,
            new PassThroughStringLocalizer<MailingListMembersRecipeStep>());

        var context = new RecipeExecutionContext
        {
            Name = MailingListMembersRecipeStep.RecipeName,
            Step = new JsonObject
            {
                ["name"] = MailingListMembersRecipeStep.RecipeName,
                [MailingListMembersRecipeStep.EntriesName] = new JsonArray(CatalogDeploymentSerializer.Export(entry)),
            },
        };

        await step.ExecuteAsync(context);

        return context;
    }

    private static MailingListMember Member(MailingListMemberStatus status, DateTime? unsubscribedUtc, MailingListSyncState syncState)
        => new()
        {
            ItemId = "member1",
            ListId = "list1",
            NormalizedEmail = "ada@example.com",
            Contact = new ContactInfo { Email = "ada@example.com" },
            Status = status,
            UnsubscribedUtc = unsubscribedUtc,
            StatusChangedUtc = new DateTime(2026, 11, 21, 9, 0, 0, DateTimeKind.Utc),
            SyncState = syncState,
        };
}
