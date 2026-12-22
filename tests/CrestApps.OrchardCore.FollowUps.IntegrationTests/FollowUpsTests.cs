using System.Net;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.FollowUps.Workflows;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Retention;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Users;
using OrchardCore.Workflows.Models;
using YesSql;

namespace CrestApps.OrchardCore.FollowUps.IntegrationTests;

/// <summary>
/// Follow-ups on a real site: a due step is sent once however often its queue item comes back, a pause that lands while
/// a step is on its way neither loses the step's record nor sends it again, a workflow follows a step, the settings are
/// imported, and the admin pages open and act.
/// </summary>
[Collection(FollowUpsSiteCollection.Name)]
public sealed class FollowUpsTests
{
    private readonly FollowUpsSiteFixture _site;

    public FollowUpsTests(FollowUpsSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task ADueStep_IsSentOnce_WhenItsQueueItemIsDeliveredAgain()
    {
        // Arrange
        var followUpId = await _site.ScheduleAsync("redelivered");

        // Act
        await _site.RunQueueAsync();
        await _site.RedeliverAsync(followUpId);
        await _site.RunQueueAsync();

        // Assert
        var followUp = await _site.LoadAsync(followUpId);
        Assert.Equal(1, TestFollowUpHandler.SentAbout("redelivered"));
        Assert.Equal([FollowUpStepStatus.Sent, FollowUpStepStatus.Scheduled], followUp.Steps.Select(step => step.Status));
        Assert.Equal(FollowUpState.Active, followUp.State);
    }

    [Fact]
    public async Task AStepSentWhileItsFollowUpIsPausedOnTheSite_IsRecorded_AndNotSentAgain()
    {
        // Arrange: while the step is being sent, an administrator chooses Pause.
        var followUpId = await _site.ScheduleAsync("paused");
        using var client = await _site.CreateClientAsync();
        TestFollowUpHandler.WhileSending("paused", _ => PostAsync(client, followUpId, "pause"));

        // Act
        await _site.RunQueueAsync();

        // Assert
        var followUp = await _site.LoadAsync(followUpId);
        Assert.Equal(FollowUpState.Paused, followUp.State);
        Assert.Equal([FollowUpStepStatus.Sent, FollowUpStepStatus.Scheduled], followUp.Steps.Select(step => step.Status));

        // Act: resumed, and delivered again at once.
        await PostAsync(client, followUpId, "resume");
        await _site.RedeliverAsync(followUpId);
        await _site.RunQueueAsync();

        // Assert
        followUp = await _site.LoadAsync(followUpId);
        Assert.Equal(FollowUpState.Active, followUp.State);
        Assert.Equal(1, TestFollowUpHandler.SentAbout("paused"));
    }

    [Fact]
    public async Task AWorkflowThatStartsWithADueStep_CanCancelTheFollowUp()
    {
        // Arrange: a workflow cancels the follow-ups of the record "by-workflow" after their first step.
        await AddWorkflowAsync("cancel", TestFollowUpHandler.Kind, nameof(CancelFollowUpTask), new JsonObject
        {
            ["FollowUpKind"] = "{{ Workflow.Input.Kind }}",
            ["SubjectKind"] = "{{ Workflow.Input.SubjectKind }}",
            ["SubjectId"] = "{% if Workflow.Input.SubjectId == 'by-workflow' %}by-workflow{% endif %}",
            ["Reason"] = "Step {{ Workflow.Input.Step }} of {{ Workflow.Input.StepCount }} was enough.",
        });

        var followUpId = await _site.ScheduleAsync("by-workflow");

        // Act
        await _site.RunQueueAsync();

        // Assert
        var followUp = await _site.LoadAsync(followUpId);
        Assert.Equal(1, TestFollowUpHandler.SentAbout("by-workflow"));
        Assert.Equal(FollowUpState.Canceled, followUp.State);
        Assert.Equal("Step 1 of 2 was enough.", followUp.StateReason);
        Assert.Equal([FollowUpStepStatus.Sent, FollowUpStepStatus.Canceled], followUp.Steps.Select(step => step.Status));
    }

    [Fact]
    public async Task TheSettingsRecipeStep_SetsAKindsSchedule()
    {
        // Act
        await _site.RunRecipeAsync(new JsonObject
        {
            ["name"] = "FollowUpSettings",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Settings",
                ["FollowUpSettings"] = new JsonObject
                {
                    ["RetentionDays"] = 90,
                    ["Kinds"] = new JsonObject
                    {
                        // A kind that isn't registered is kept for when its feature is turned on.
                        ["LaterFollowUp"] = new JsonObject { ["Enabled"] = false },
                        [TestFollowUpHandler.Kind] = new JsonObject
                        {
                            ["Enabled"] = true,
                            ["Offsets"] = new JsonArray("1.00:00:00", "300.00:00:00"),
                            ["SendWindow"] = new JsonObject { ["HoursScheduleId"] = "weekdays" },
                        },
                    },
                },
            }),
        });

        // Assert
        var settings = await _site.InTenantAsync(services => services.GetRequiredService<IFollowUpKindCatalog>().GetSettingsAsync(TestFollowUpHandler.Kind));
        Assert.True(settings.Enabled);
        Assert.Equal([TimeSpan.FromDays(1), TimeSpan.FromDays(300)], settings.Offsets);
        Assert.Equal("weekdays", settings.SendWindow.HoursScheduleId);

        // The nightly task keeps ended follow-ups that long.
        var nowUtc = DateTime.UtcNow;
        var cutoffUtc = await _site.InTenantAsync(services => Task.FromResult(
            services.GetServices<IRetentionPolicy>().Single(policy => policy.Name == "FollowUps").TryGetCutoff(nowUtc, out var cutoff) ? cutoff : default));
        Assert.Equal(nowUtc.AddDays(-90), cutoffUtc);
    }

    [Fact]
    public async Task AnErasureRequest_CancelsThePersonsFollowUps_AndRemovesWhoTheyWereFor()
    {
        // Arrange
        var followUpId = await _site.ScheduleAsync("erased", recipient: new PartyRef(PartyKinds.User, "erased-person"));

        // Act
        var result = await _site.InTenantAsync(async services =>
        {
            var erased = await services.GetRequiredService<IPersonalDataService>().AnonymizeAsync(new PersonalDataSubject("erased-person"), replacementText: null);

            await services.GetRequiredService<ISession>().SaveChangesAsync();

            return erased;
        });
        await _site.RunQueueAsync();

        // Assert
        var followUp = await _site.LoadAsync(followUpId);
        Assert.Equal(1, result.Records["FollowUp"]);
        Assert.Equal(FollowUpState.Canceled, followUp.State);
        Assert.True(followUp.Recipient.IsEmpty);
        Assert.Equal(0, TestFollowUpHandler.SentAbout("erased"));
    }

    [Fact]
    public async Task TheAdminPages_Open_ForAnAdministrator_AndNotForOthers()
    {
        // Arrange
        var followUpId = await _site.ScheduleAsync("pages");
        await _site.CreateUserAsync("visitor");
        using var admin = await _site.CreateClientAsync();
        using var visitor = await _site.CreateClientAsync("visitor");

        foreach (var path in new[] { "Admin/follow-ups", $"Admin/follow-ups/{followUpId}", "Admin/Settings/followUps" })
        {
            // Act
            using var allowed = await admin.GetAsync(path, TestContext.Current.CancellationToken);
            using var refused = await visitor.GetAsync(path, TestContext.Current.CancellationToken);

            // Assert
            Assert.True(allowed.StatusCode == HttpStatusCode.OK, $"{path} answered {(int)allowed.StatusCode}.");
            Assert.Contains("Integration follow-up", await allowed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
            Assert.True(refused.StatusCode != HttpStatusCode.OK, $"{path} opened for a visitor.");
        }
    }

    [Fact]
    public async Task AStepThatAWorkflowSends_IsTriedAgain_WhenTheWorkflowFails()
    {
        // Arrange: a kind without a handler, and a workflow whose task fails the first time.
        // Another workflow starts with the same event for another kind, so it does nothing here.
        await AddWorkflowAsync("flaky0", FlakyWorkflowTask.Kind, nameof(FlakyWorkflowTask), []);
        await AddWorkflowAsync("other0", "AnotherFollowUp", nameof(SendingWorkflowTask), []);
        var followUpId = await _site.ScheduleAsync("flaky", FlakyWorkflowTask.Kind);

        // Act
        await _site.RunQueueAsync();

        // Assert: Orchard Core catches the exception, and the step still counts as not sent.
        var followUp = await _site.LoadAsync(followUpId);
        Assert.Equal(1, FlakyWorkflowTask.RunsAbout("flaky"));
        Assert.Equal(FollowUpStepStatus.Scheduled, followUp.Steps[0].Status);
        Assert.Equal(1, followUp.AttemptCount);

        // And an administrator finds the failed workflow.
        Assert.Equal(1, await CountFaultedWorkflowsAsync("flaky0"));

        // Act
        await _site.RedeliverAsync(followUpId);
        await _site.RunQueueAsync();

        // Assert
        followUp = await _site.LoadAsync(followUpId);
        Assert.Equal(2, FlakyWorkflowTask.RunsAbout("flaky"));
        Assert.Equal(FollowUpStepStatus.Sent, followUp.Steps[0].Status);
    }

    [Fact]
    public async Task AStepThatOneOfTwoWorkflowsSent_IsNotSentAgain_WhenTheOtherFails()
    {
        // Arrange: a kind without a handler, one workflow that works and one that always fails.
        await AddWorkflowAsync("steady", SendingWorkflowTask.Kind, nameof(SendingWorkflowTask), new JsonObject { ["Label"] = "steady" });
        await AddWorkflowAsync("broken", SendingWorkflowTask.Kind, nameof(SendingWorkflowTask), new JsonObject { ["Label"] = "broken", ["Fails"] = true });
        var followUpId = await _site.ScheduleAsync("two-workflows", SendingWorkflowTask.Kind);

        // Act
        await _site.RunQueueAsync();
        await _site.RedeliverAsync(followUpId);
        await _site.RunQueueAsync();

        // Assert: the recipient hears once, and the failed workflow is kept for an administrator.
        var followUp = await _site.LoadAsync(followUpId);
        Assert.Equal(1, SendingWorkflowTask.Runs("steady", "two-workflows"));
        Assert.Equal(1, SendingWorkflowTask.Runs("broken", "two-workflows"));
        Assert.Equal([FollowUpStepStatus.Sent, FollowUpStepStatus.Scheduled], followUp.Steps.Select(step => step.Status));
        Assert.Equal(1, await CountFaultedWorkflowsAsync("broken"));
    }

    [Fact]
    public async Task RemovingAContentItem_CancelsItsFollowUps()
    {
        // Arrange
        await _site.RunRecipeAsync(Recipe(new JsonObject
        {
            ["name"] = "ContentDefinition",
            ["ContentTypes"] = new JsonArray(new JsonObject
            {
                ["Name"] = "Proposal",
                ["DisplayName"] = "Proposal",
                ["Settings"] = new JsonObject(),
                ["ContentTypePartDefinitionRecords"] = new JsonArray(),
            }),
            ["ContentParts"] = new JsonArray(),
        }));
        var (contentItemId, followUpId) = await _site.InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var proposal = await contentManager.NewAsync("Proposal");
            await contentManager.CreateAsync(proposal, VersionOptions.Published);

            var followUp = await services.GetRequiredService<IFollowUpService>()
                .ScheduleAsync(TestFollowUpHandler.Kind, new RecordRef(RecordKinds.ContentItem, proposal.ContentItemId), DateTime.UtcNow);
            await services.GetRequiredService<ISession>().SaveChangesAsync();

            return (proposal.ContentItemId, followUp.ItemId);
        });

        // Act
        await _site.InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            await contentManager.RemoveAsync(await contentManager.GetAsync(contentItemId));
            await services.GetRequiredService<ISession>().SaveChangesAsync();

            return true;
        });

        // Assert: at once, without waiting for the next step.
        var stored = await _site.LoadAsync(followUpId);
        Assert.Equal(FollowUpState.Canceled, stored.State);
        Assert.Equal("The record was deleted.", stored.StateReason);
    }

    [Fact]
    public async Task FollowUpsOfADeletedRecord_AreSeenAndCanceled_ByWhoMayManageFollowUps()
    {
        // Arrange: a reader with the View permission only, and a follow-up whose record was deleted since.
        await _site.RunRecipeAsync(Recipe(new JsonObject
        {
            ["name"] = "Roles",
            ["Roles"] = new JsonArray(new JsonObject
            {
                ["Name"] = "FollowUpReader",
                ["Description"] = "Reads follow-ups.",
                ["PermissionBehavior"] = "Add",
                ["Permissions"] = new JsonArray("AccessAdminPanel", "ViewFollowUps"),
            }),
        }));
        await _site.CreateUserAsync("reader", "FollowUpReader");
        var recipientId = await _site.CreateUserAsync("secret.recipient");
        var followUpId = await _site.ScheduleAsync("removed", TestFollowUpHandler.AccessKind, recipient: new PartyRef(PartyKinds.User, recipientId));
        using var admin = await _site.CreateClientAsync();
        using var reader = await _site.CreateClientAsync("reader");
        var before = await admin.GetStringAsync($"Admin/follow-ups/{followUpId}", TestContext.Current.CancellationToken);
        var list = $"Admin/follow-ups?Kind={TestFollowUpHandler.AccessKind}&pagesize=100";
        var listedBefore = await admin.GetStringAsync(list, TestContext.Current.CancellationToken);
        TestRecordSource.Delete("removed");

        // Act
        var listed = await admin.GetStringAsync(list, TestContext.Current.CancellationToken);
        var readerList = await reader.GetStringAsync(list, TestContext.Current.CancellationToken);
        using var readerPage = await reader.GetAsync($"Admin/follow-ups/{followUpId}", TestContext.Current.CancellationToken);
        using var response = await admin.GetAsync($"Admin/follow-ups/{followUpId}", TestContext.Current.CancellationToken);

        // Assert: the administrator sees the follow-up and that its record is gone, not who it was for. While the record was
        // there both pages named the user, though no feature of this site registers a source of users.
        Assert.Contains("secret.recipient", before, StringComparison.Ordinal);
        Assert.Contains("secret.recipient", listedBefore, StringComparison.Ordinal);
        Assert.Contains("TestRecord:removed", listed, StringComparison.Ordinal);
        Assert.DoesNotContain("TestRecord:removed", readerList, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, readerPage.StatusCode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("This record was deleted.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("secret.recipient", page, StringComparison.Ordinal);
        Assert.DoesNotContain("secret.recipient", listed, StringComparison.Ordinal);

        // Act and assert: it can be canceled, and not paused.
        var token = OrchardTestHost.AntiforgeryToken(page);
        using var paused = await SendAsync(admin, followUpId, "pause", token);
        Assert.Equal(HttpStatusCode.NotFound, paused.StatusCode);
        using var canceled = await SendAsync(admin, followUpId, "cancel", token);
        Assert.Equal(HttpStatusCode.Redirect, canceled.StatusCode);
        Assert.Equal(FollowUpState.Canceled, (await _site.LoadAsync(followUpId)).State);
    }

    [Fact]
    public async Task FollowUpsOfARecordTheUserMayNotSee_AreHidden_AndCannotBeChanged()
    {
        // Arrange: a clerk with every follow-up permission, who may not see the records whose id starts with "hidden".
        await _site.RunRecipeAsync(Recipe(new JsonObject
        {
            ["name"] = "Roles",
            ["Roles"] = new JsonArray(new JsonObject
            {
                ["Name"] = "FollowUpClerk",
                ["Description"] = "Works on follow-ups.",
                ["PermissionBehavior"] = "Add",
                ["Permissions"] = new JsonArray("AccessAdminPanel", "ViewFollowUps", "ManageFollowUps"),
            }),
        }));
        await _site.CreateUserAsync("clerk", "FollowUpClerk");

        // Two follow-ups the clerk may see, first and last, around more than a page of others.
        var first = await _site.ScheduleAsync("shown-first", TestFollowUpHandler.AccessKind);
        var hidden = new List<string>();

        for (var number = 0; number < 12; number++)
        {
            hidden.Add(await _site.ScheduleAsync($"hidden-{number}", TestFollowUpHandler.AccessKind));
        }

        var last = await _site.ScheduleAsync("shown-last", TestFollowUpHandler.AccessKind);
        using var admin = await _site.CreateClientAsync();
        using var clerk = await _site.CreateClientAsync("clerk");
        var list = $"Admin/follow-ups?Kind={TestFollowUpHandler.AccessKind}";

        // Act
        var everything = await admin.GetStringAsync(list, TestContext.Current.CancellationToken);
        var visible = await clerk.GetStringAsync(list, TestContext.Current.CancellationToken);

        // Assert: both on one page for the clerk, with nothing about the others, not even a second page.
        Assert.Contains("pagenum=2", everything, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("TestRecord:shown-first", visible, StringComparison.Ordinal);
        Assert.Contains("TestRecord:shown-last", visible, StringComparison.Ordinal);
        Assert.DoesNotContain("TestRecord:hidden", visible, StringComparison.Ordinal);
        Assert.DoesNotContain("pagenum=", visible, StringComparison.OrdinalIgnoreCase);

        // Act and assert: the pages and actions of a hidden one answer as if it did not exist.
        using var page = await clerk.GetAsync($"Admin/follow-ups/{hidden[0]}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, page.StatusCode);

        var token = OrchardTestHost.AntiforgeryToken(await clerk.GetStringAsync($"Admin/follow-ups/{first}", TestContext.Current.CancellationToken));

        foreach (var action in new[] { "pause", "resume", "cancel" })
        {
            using var refused = await SendAsync(clerk, hidden[0], action, token);
            Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        }

        Assert.Equal(FollowUpState.Active, (await _site.LoadAsync(hidden[0])).State);

        using var accepted = await SendAsync(clerk, last, "cancel", token);
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        Assert.Equal(FollowUpState.Canceled, (await _site.LoadAsync(last)).State);
    }

    [Fact]
    public async Task FollowUpsOfARecordKindNobodyAnswersFor_AreHidden()
    {
        // Arrange: no module says who may see the records of this kind.
        var followUpId = await _site.InTenantAsync(async services =>
        {
            var followUp = await services.GetRequiredService<IFollowUpService>().ScheduleAsync(TestFollowUpHandler.Kind, new RecordRef("UnknownRecord", "1"), DateTime.UtcNow);
            await services.GetRequiredService<ISession>().SaveChangesAsync();

            return followUp.ItemId;
        });
        using var admin = await _site.CreateClientAsync();

        // Act
        using var page = await admin.GetAsync($"Admin/follow-ups/{followUpId}", TestContext.Current.CancellationToken);
        var list = await admin.GetStringAsync("Admin/follow-ups?State=All&pagesize=100", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, page.StatusCode);
        Assert.DoesNotContain("UnknownRecord:1", list, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheTimeline_NamesTheUsers_ByTheNameTheyHaveNow()
    {
        // Arrange
        var userId = await _site.CreateUserAsync("casey", "Administrator");
        var followUpId = await _site.ScheduleAsync("named", createdBy: userId);
        using (var casey = await _site.CreateClientAsync("casey"))
        {
            await PostAsync(casey, followUpId, "pause");
        }

        // Act: Casey gets another user name.
        await _site.InTenantAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();

            return await users.SetUserNameAsync(await users.FindByIdAsync(userId), "casey.jones");
        });
        using var admin = await _site.CreateClientAsync();
        var page = await admin.GetStringAsync($"Admin/follow-ups/{followUpId}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("by casey.jones", page, StringComparison.Ordinal);
        Assert.Contains("Paused by casey.jones", page, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("by casey.<", page, StringComparison.Ordinal);
        Assert.DoesNotContain(userId, page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASendWindowThatNeverOpens_IsWarnedAbout_InTheSettingsAndOnTheTimeline()
    {
        // Arrange
        const string prefix = "ISite.FollowUpSettings." + TestFollowUpHandler.WindowKind + ".";
        var followUpId = await _site.ScheduleAsync("never-opens", TestFollowUpHandler.WindowKind);
        using var admin = await _site.CreateClientAsync();
        var page = await admin.GetStringAsync("Admin/Settings/followUps", TestContext.Current.CancellationToken);
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page),
            ["ISite.FollowUpSettings.RetentionDays"] = "365",
            [prefix + "Schedule"] = "1, 300",
            [prefix + "Enabled"] = "true",
            [prefix + "HoursScheduleId"] = ClosedHoursSource.ScheduleId,
        };

        foreach (var kind in new[] { TestFollowUpHandler.Kind, TestFollowUpHandler.AccessKind, FlakyWorkflowTask.Kind, SendingWorkflowTask.Kind })
        {
            form[$"ISite.FollowUpSettings.{kind}.Schedule"] = "1, 300";
            form[$"ISite.FollowUpSettings.{kind}.Enabled"] = "true";
        }

        // Act
        using var saved = await admin.PostAsync("Admin/Settings/followUps", new FormUrlEncodedContent(form), TestContext.Current.CancellationToken);
        var settings = await admin.GetStringAsync("Admin/Settings/followUps", TestContext.Current.CancellationToken);
        await _site.RunQueueAsync();
        var timeline = await admin.GetStringAsync($"Admin/follow-ups/{followUpId}", TestContext.Current.CancellationToken);

        // Assert: the settings are kept, with a warning, and the step waits.
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Contains("The send window is never open", settings, StringComparison.Ordinal);
        Assert.Contains("the send window is never open", timeline, StringComparison.Ordinal);
        Assert.Equal(0, TestFollowUpHandler.SentAbout("never-opens"));

        // Act: corrected, and looked at again.
        await _site.RunRecipeAsync(Recipe(new JsonObject
        {
            ["name"] = "Settings",
            ["FollowUpSettings"] = new JsonObject
            {
                ["Kinds"] = new JsonObject
                {
                    [TestFollowUpHandler.WindowKind] = new JsonObject { ["Enabled"] = true, ["Offsets"] = new JsonArray("1.00:00:00", "300.00:00:00") },
                },
            },
        }));
        await _site.RedeliverAsync(followUpId);
        await _site.RunQueueAsync();

        // Assert
        Assert.Equal(1, TestFollowUpHandler.SentAbout("never-opens"));
    }

    private Task<int> CountFaultedWorkflowsAsync(string id)
        => _site.InTenantAsync(async services => (await services.GetRequiredService<ISession>().Query<Workflow>().ListAsync())
            .Count(workflow => workflow.WorkflowTypeId == $"4kx0testfollowuptype{id}" && workflow.Status == WorkflowStatus.Faulted));

    private static JsonObject Recipe(JsonObject step)
        => new()
        {
            ["name"] = "FollowUpsTest",
            ["steps"] = new JsonArray(step),
        };

    // A workflow that starts with a due step of a kind and runs one task.
    private Task AddWorkflowAsync(string id, string kind, string task, JsonObject taskProperties)
        => _site.RunRecipeAsync(Recipe(new JsonObject
        {
            ["name"] = "WorkflowType",
            ["data"] = new JsonArray(new JsonObject
            {
                ["WorkflowTypeId"] = $"4kx0testfollowuptype{id}",
                ["Name"] = $"Follow-up {id}",
                ["IsEnabled"] = true,
                ["IsSingleton"] = false,
                ["DeleteFinishedWorkflows"] = false,
                ["Activities"] = new JsonArray(
                    new JsonObject
                    {
                        ["ActivityId"] = $"4kx0testfollowupevnt{id}",
                        ["Name"] = nameof(FollowUpDueEvent),
                        ["X"] = 10,
                        ["Y"] = 10,
                        ["IsStart"] = true,
                        ["Properties"] = new JsonObject { ["FollowUpKind"] = kind },
                    },
                    new JsonObject
                    {
                        ["ActivityId"] = $"4kx0testfollowuptask{id}",
                        ["Name"] = task,
                        ["X"] = 300,
                        ["Y"] = 10,
                        ["IsStart"] = false,
                        ["Properties"] = taskProperties,
                    }),
                ["Transitions"] = new JsonArray(new JsonObject
                {
                    ["SourceActivityId"] = $"4kx0testfollowupevnt{id}",
                    ["SourceOutcomeName"] = "Done",
                    ["DestinationActivityId"] = $"4kx0testfollowuptask{id}",
                }),
            }),
        }));

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string followUpId, string action, string token)
        => await client.PostAsync($"Admin/follow-ups/{followUpId}/{action}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
        }), TestContext.Current.CancellationToken);

    private static async Task PostAsync(HttpClient client, string followUpId, string action)
    {
        var page = await client.GetStringAsync($"Admin/follow-ups/{followUpId}", TestContext.Current.CancellationToken);
        using var response = await SendAsync(client, followUpId, action, OrchardTestHost.AntiforgeryToken(page));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }
}
