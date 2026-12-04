using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Core.Sync;
using CrestApps.OrchardCore.MailingLists.Mailchimp.Models;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.MailingLists.Mailchimp;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Documents;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// A list that moves to another provider, or to another place at its provider (another Mailchimp audience), sends its
/// members there in the background, however it is saved: from the editor, a recipe or a deployment. A list not set up at
/// its provider yet sends nothing until it is.
/// </summary>
public sealed class MailingListProviderChangeTests : IDisposable
{
    private readonly MailchimpTestContext _mailchimp = new();
    private readonly ResumableStepsDocument _steps = new();

    [Fact]
    public async Task AListDeployedFromASiteWhereItUsesMailchimp_OntoASiteWhereItIsLocal_SendsItsMembersToMailchimp()
    {
        // Arrange: kept on this site.
        var handler = Handler();
        var list = new MailingList { ItemId = "list1", Name = "news", ProviderName = MailingListsConstants.LocalProviderName };
        await handler.CreatingAsync(new CreatingContext<MailingList>(list), TestContext.Current.CancellationToken);

        // Act: the deployment carries the other site's properties, its marker included, which already names Mailchimp.
        var deployed = JsonNode.Parse($$"""
            {
              "ProviderName": "Mailchimp",
              "Properties": {
                "MailchimpListSettings": { "AudienceId": "{{MailchimpTestContext.AudienceId}}" },
                "MailingListProviderMarker": { "ProviderName": "Mailchimp", "Destination": "Mailchimp|{{MailchimpTestContext.AudienceId}}" }
              }
            }
            """).AsObject();
        await handler.UpdatingAsync(new UpdatingContext<MailingList>(list, deployed), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Mailchimp", list.ProviderName);
        Assert.Equal("Mailchimp|" + MailchimpTestContext.AudienceId, Requested("list1"));
    }

    [Fact]
    public async Task AListMovedToMailchimpWithoutAnAudience_SendsNothing_UntilAnAudienceIsChosen()
    {
        // Arrange
        var handler = Handler();
        var list = new MailingList { ItemId = "list1", Name = "news", ProviderName = MailingListsConstants.LocalProviderName };
        await handler.CreatingAsync(new CreatingContext<MailingList>(list), TestContext.Current.CancellationToken);

        // Act: the editor moves it to Mailchimp before the Mailchimp card has an audience.
        list.ProviderName = "Mailchimp";
        await handler.UpdatingAsync(new UpdatingContext<MailingList>(list, new JsonObject()), TestContext.Current.CancellationToken);
        var requestedWithoutAudience = _steps.Pending.ContainsKey(MailingListProviderResyncStep.StepName);

        list.Put(new MailchimpListSettings { AudienceId = MailchimpTestContext.AudienceId });
        await handler.UpdatingAsync(new UpdatingContext<MailingList>(list, new JsonObject()), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(requestedWithoutAudience);
        Assert.Equal("Mailchimp|" + MailchimpTestContext.AudienceId, Requested("list1"));
    }

    [Fact]
    public async Task AListMovedToAnotherMailchimpAudience_SendsItsMembersToTheNewAudience()
    {
        // Arrange
        var handler = Handler();
        var list = MailchimpTestContext.List();
        await handler.CreatingAsync(new CreatingContext<MailingList>(list), TestContext.Current.CancellationToken);

        // Act
        list.Put(new MailchimpListSettings { AudienceId = "aud456" });
        await handler.UpdatingAsync(new UpdatingContext<MailingList>(list, new JsonObject()), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Mailchimp|aud456", Requested(list.ItemId));
    }

    [Fact]
    public async Task AListSavedAgainAtTheSamePlace_SendsNothing()
    {
        // Arrange
        var handler = Handler();
        var list = MailchimpTestContext.List();
        await handler.CreatingAsync(new CreatingContext<MailingList>(list), TestContext.Current.CancellationToken);

        // Act
        await handler.UpdatingAsync(new UpdatingContext<MailingList>(list, new JsonObject()), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(_steps.Pending.ContainsKey(MailingListProviderResyncStep.StepName));
    }

    [Fact]
    public async Task AListMovedBackToTheSite_SendsNothing()
    {
        // Arrange
        var handler = Handler();
        var list = MailchimpTestContext.List();
        await handler.CreatingAsync(new CreatingContext<MailingList>(list), TestContext.Current.CancellationToken);

        // Act
        list.ProviderName = MailingListsConstants.LocalProviderName;
        await handler.UpdatingAsync(new UpdatingContext<MailingList>(list, new JsonObject()), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(_steps.Pending.ContainsKey(MailingListProviderResyncStep.StepName));
    }

    public void Dispose()
        => _mailchimp.Dispose();

    private string Requested(string listId)
        => _steps.Pending.TryGetValue(MailingListProviderResyncStep.StepName, out var context) && context.Data.TryGetValue(listId, out var destination)
            ? destination
            : null;

    private MailingListHandler Handler()
    {
        var documents = new Mock<IDocumentManager<ResumableStepsDocument>>();
        documents.Setup(manager => manager.GetOrCreateMutableAsync(It.IsAny<Func<Task<ResumableStepsDocument>>>())).ReturnsAsync(_steps);

        var providers = new Mock<IMailingListProviderResolver>();
        providers.Setup(resolver => resolver.Find("Mailchimp")).Returns(_mailchimp.Provider);

        return new MailingListHandler(
            store: null,
            settingsValidators: [],
            steps: new ResumableSteps(documents.Object),
            providers: providers.Object,
            Mock.Of<IHttpContextAccessor>(),
            Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc)),
            new PassThroughStringLocalizer<MailingListHandler>());
    }
}
