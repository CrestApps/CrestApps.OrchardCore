using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;

namespace CrestApps.OrchardCore.Tests.MailingLists.Mailchimp;

/// <summary>
/// Mailchimp takes the members it doesn't have yet in one call, and changes no member it has; the rest, and every member
/// with tags, go one by one.
/// </summary>
public sealed class MailchimpBatchTests
{
    private static readonly string _listPath = $"/3.0/lists/{MailchimpTestContext.AudienceId}";

    [Fact]
    public async Task UpsertBatchAsync_AddsTheNewMembers_WithoutChangingOnesMailchimpHas()
    {
        // Arrange: Mailchimp adds ada and reports nothing for bob, whom it has.
        using var context = new MailchimpTestContext();
        context.Handler.Answer(HttpMethod.Post, _listPath, """{"new_members":[{"id":"h1","email_address":"ada@example.com"}],"updated_members":[],"errors":[]}""");

        var list = MailchimpTestContext.List(MailingListConfirmation.None, settings => settings.SendNameMergeFields = false);
        var ada = Member("member-1", "ada@example.com");
        var bob = Member("member-2", "bob@example.com");

        // Act
        var results = await context.Provider.UpsertBatchAsync(list, [ada, bob], TestContext.Current.CancellationToken);

        // Assert: only ada is settled; bob goes one by one.
        Assert.True(Assert.Single(results).Value.Succeeded);
        Assert.True(results.ContainsKey("member-1"));

        var (_, _, _, body) = Assert.Single(context.Handler.Calls);
        Assert.False(body["update_existing"]!.GetValue<bool>());
        Assert.Equal(2, body["members"]!.AsArray().Count);
        Assert.Equal("subscribed", body["members"]![0]!["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task UpsertBatchAsync_AListWithTags_SendsItsMembersOneByOne()
    {
        // Arrange
        using var context = new MailchimpTestContext();
        var list = MailchimpTestContext.List(MailingListConfirmation.None, settings => settings.Tags = ["website"]);

        // Act
        var results = await context.Provider.UpsertBatchAsync(list, [Member("member-1", "ada@example.com")], TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(results);
        Assert.Empty(context.Handler.Calls);
    }

    [Fact]
    public async Task Push_AddsTheMembersOwnTagsToTheListsTags()
    {
        // Arrange
        using var context = new MailchimpTestContext();
        var path = MailchimpTestContext.MemberPath("ada@example.com");
        context.Handler.Answer(HttpMethod.Put, path, """{"id":"x","status":"subscribed"}""");
        context.Handler.Answer(HttpMethod.Post, path + "/tags", "{}");

        var list = MailchimpTestContext.List(MailingListConfirmation.None, settings => settings.Tags = ["website"]);
        var member = Member("member-1", "ada@example.com");
        member.Tags = ["trade-fair", "Website"];

        // Act
        await context.Provider.PushAsync(list, member, MailingListPushKind.Upsert, TestContext.Current.CancellationToken);

        // Assert: each tag once.
        var (_, _, _, body) = Assert.Single(context.Handler.CallsTo(HttpMethod.Post, path + "/tags"));
        Assert.Equal(["website", "trade-fair"], body["tags"]!.AsArray().Select(tag => tag!["name"]!.GetValue<string>()));
    }

    private static MailingListMember Member(string id, string email)
    {
        var member = MailchimpTestContext.Member(email, MailingListMemberStatus.Subscribed);
        member.ItemId = id;

        return member;
    }
}
