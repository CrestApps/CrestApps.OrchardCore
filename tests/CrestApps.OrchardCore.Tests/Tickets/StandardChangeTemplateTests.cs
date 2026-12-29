using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// A standard change skips approval, so its template needs a second person (WP-33): someone who may approve changes and
/// wrote none of the plan, or the CAB that approved the change it comes from. The approval is of one plan, so a template
/// whose plan changes is no longer one, and content that merely says it is an approved template is not believed.
/// </summary>
public sealed class StandardChangeTemplateTests
{
    private const string Plan = "Restart the print spooler.\nCheck the queue.";

    private static readonly Permission _manage = TicketsChangesPermissions.ManageChanges;
    private static readonly Permission _approve = TicketsChangesPermissions.ApproveChanges;

    [Fact]
    public async Task Writer_WhoMayApprove_CantMakeItATemplate()
    {
        // Arrange: riley writes the plan.
        var harness = await WithDraftAsync("riley");

        // Act
        var errors = await harness.SignIn("riley").PostAsync("c-1", model => model.IsTemplate = true, _manage, _approve);

        // Assert
        Assert.Equal(["Someone who may approve changes and didn't write any of the plan makes it a template."], errors);
        Assert.False(harness.Part("c-1").IsTemplate);
    }

    [Fact]
    public async Task SomeoneElse_WhoMayApprove_MakesItATemplate()
    {
        // Arrange
        var harness = await WithDraftAsync("riley");

        // Act: pat's browser posts the plan with its own line endings, which is the same plan.
        var errors = await harness.SignIn("pat").PostAsync("c-1", model =>
        {
            model.IsTemplate = true;
            model.ImplementationPlan = Plan.ReplaceLineEndings("\r\n");
        }, _approve);

        // Assert
        var part = harness.Part("c-1");

        Assert.Empty(errors);
        Assert.True(ChangePlan.IsApprovedTemplate(part));
        Assert.Equal("pat-id", part.TemplateApproval.ApprovedById);
        Assert.Equal(["riley-id"], part.PlanWriterIds);
    }

    [Fact]
    public async Task SomeoneElse_WhoOnlyManagesChanges_CantMakeItATemplate()
    {
        // Arrange
        var harness = await WithDraftAsync("riley");

        // Act
        var errors = await harness.SignIn("pat").PostAsync("c-1", model => model.IsTemplate = true, _manage);

        // Assert
        Assert.Single(errors);
        Assert.False(harness.Part("c-1").IsTemplate);
    }

    [Fact]
    public async Task Approver_WhoChangesThePlan_CantMakeItATemplate()
    {
        // Arrange
        var harness = await WithDraftAsync("riley");

        // Act: with the plan in one save, and after the plan in a later one.
        var together = await harness.SignIn("pat").PostAsync("c-1", model =>
        {
            model.IsTemplate = true;
            model.BackoutPlan = "Start it again.";
        }, _manage, _approve);
        var planOnly = await harness.SignIn("pat").PostAsync("c-1", model => model.BackoutPlan = "Start it again.", _manage, _approve);
        var later = await harness.SignIn("pat").PostAsync("c-1", model => model.IsTemplate = true, _manage, _approve);

        // Assert: pat is a writer now, so neither of the two may approve it; a third person may.
        Assert.Single(together);
        Assert.Empty(planOnly);
        Assert.Single(later);
        Assert.Equal(["riley-id", "pat-id"], harness.Part("c-1").PlanWriterIds);
        Assert.Empty(await harness.SignIn("kim").PostAsync("c-1", model => model.IsTemplate = true, _approve));
        Assert.True(harness.Part("c-1").IsTemplate);
    }

    [Fact]
    public async Task PlanWrittenByTheSite_CantBeApprovedByOnePerson()
    {
        // Arrange: a workflow or an import without a signed-in person wrote it, so nobody knows whose plan it is.
        var harness = await WithDraftAsync(writer: null);

        // Act
        var errors = await harness.SignIn("pat").PostAsync("c-1", model => model.IsTemplate = true, _approve);

        // Assert: it can still be approved as a normal change, by its CAB.
        Assert.Single(errors);
        Assert.False(harness.Part("c-1").IsTemplate);
    }

    [Fact]
    public async Task OnlyAStandardChange_IsATemplate()
    {
        // Arrange
        var harness = await WithDraftAsync("riley", ChangeType.Normal);

        // Act
        var errors = await harness.SignIn("pat").PostAsync("c-1", model => model.IsTemplate = true, _approve);

        // Assert
        Assert.Equal(["Only a standard change is a template."], errors);
    }

    [Fact]
    public async Task Template_WhosePlanChanges_IsNoLongerOne()
    {
        // Arrange: a template, and a standard change made from it before the plan changed.
        var harness = await WithTemplateAsync();
        var made = await harness.SignIn("riley").Changes.CreateFromTemplateAsync("c-1", TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        await harness.PostAsync(made.Ticket.ContentItemId, SetWindow, _manage);

        // Act
        var errors = await harness.SignIn("riley").PostAsync("c-1", model => model.ImplementationPlan = "Replace the core switch.", _manage, _approve);
        var warnings = harness.Notifier.Entries.Where(entry => entry.Type == NotifyType.Warning).ToList();
        var again = await harness.SignIn("riley").Changes.CreateFromTemplateAsync("c-1", TestSecurity.User("riley"), TestContext.Current.CancellationToken);
        var submitted = await harness.Changes.MoveAsync(made.Ticket.ContentItemId, ChangeState.Assessment, TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        // Assert: the plan is saved, and nothing is made from it or scheduled with it until someone else approves it.
        Assert.Empty(errors);
        Assert.Single(warnings);
        Assert.Equal("Replace the core switch.", harness.Part("c-1").ImplementationPlan);
        Assert.False(harness.Part("c-1").IsTemplate);
        Assert.Null(harness.Part("c-1").TemplateApproval);
        Assert.Equal(["Choose a standard change template."], again.Errors);
        Assert.Equal(["The standard change template this change was made from is no longer an approved template. Make it a normal change instead."], submitted.Errors);
        Assert.Equal(ChangeState.Draft, harness.Part(made.Ticket.ContentItemId).State);
        Assert.Single(await harness.SignIn("riley").PostAsync("c-1", model => model.IsTemplate = true, _manage, _approve));
        Assert.Empty(await harness.SignIn("pat").PostAsync("c-1", model => model.IsTemplate = true, _approve));
    }

    [Fact]
    public async Task Template_IsNotEditedWithoutManageChanges()
    {
        // Arrange
        var harness = await WithTemplateAsync();

        // Act: an agent who may edit the ticket posts another type, plan and answer; the switch isn't in their form.
        var errors = await harness.SignIn("sam").PostAsync("c-1", model =>
        {
            model.Type = ChangeType.Normal;
            model.ImplementationPlan = "Replace the core switch.";
            model.Answers = new Dictionary<string, string> { ["outage"] = "Yes" };
            model.IsTemplate = false;
        });

        // Assert
        var part = harness.Part("c-1");

        Assert.Empty(errors);
        Assert.Equal(ChangeType.Standard, part.Type);
        Assert.Equal(Plan, part.ImplementationPlan);
        Assert.Empty(part.RiskAnswers);
        Assert.True(ChangePlan.IsApprovedTemplate(part));
    }

    [Fact]
    public async Task Template_WhoseWindowChanges_StaysOne()
    {
        // Arrange
        var harness = await WithTemplateAsync();

        // Act
        await harness.SignIn("riley").PostAsync("c-1", SetWindow, _manage);

        // Assert: each standard change sets its own window, so it is not part of what was approved.
        Assert.True(ChangePlan.IsApprovedTemplate(harness.Part("c-1")));
        Assert.Empty(harness.Notifier.Entries);
    }

    [Fact]
    public async Task Template_TurnedOff_NeedsApprovalAgain()
    {
        // Arrange
        var harness = await WithTemplateAsync();

        // Act
        await harness.SignIn("riley").PostAsync("c-1", model => model.IsTemplate = false, _manage);
        var off = harness.Part("c-1").IsTemplate;
        var errors = await harness.SignIn("riley").PostAsync("c-1", model => model.IsTemplate = true, _manage, _approve);

        // Assert
        Assert.False(off);
        Assert.Single(errors);
        Assert.False(harness.Part("c-1").IsTemplate);
    }

    [Fact]
    public async Task ApprovedChange_MakesATemplateOfItsPlan()
    {
        // Arrange: riley's normal change, approved by the CAB.
        var harness = await WithApprovedChangeAsync();

        // Act
        var made = await harness.SignIn("riley").Changes.CreateTemplateAsync("c-1", TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        // Assert: a template of its own; the change goes on, and a standard change can be made from the template.
        Assert.True(made.Succeeded, string.Join(" ", made.Errors));

        var template = harness.Part(made.Ticket.ContentItemId);

        Assert.True(ChangePlan.IsApprovedTemplate(template));
        Assert.Equal(harness.Part("c-1").ApprovalRequestId, template.TemplateApproval.ApprovalRequestId);
        Assert.Equal(Plan, template.ImplementationPlan);
        Assert.Null(template.PlannedStartUtc);
        Assert.False(harness.Part("c-1").IsTemplate);
        Assert.Equal(ChangeState.Approved, harness.Part("c-1").State);

        var standard = await harness.SignIn("riley").Changes.CreateFromTemplateAsync(made.Ticket.ContentItemId, TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        Assert.True(standard.Succeeded, string.Join(" ", standard.Errors));
        await harness.SignIn("riley").PostAsync(standard.Ticket.ContentItemId, SetWindow);

        var submitted = await harness.SignIn("riley").Changes.MoveAsync(standard.Ticket.ContentItemId, ChangeState.Assessment, TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        Assert.Equal(ChangeState.Scheduled, harness.Part(standard.Ticket.ContentItemId).State);
    }

    [Fact]
    public async Task ChangeThatOnlySaysItWasApproved_MakesNoTemplate()
    {
        // Arrange: one change with another change's approval, one with none, and one whose plan is not the approved one.
        var harness = await WithApprovedChangeAsync();
        var requestId = harness.Part("c-1").ApprovalRequestId;

        harness.AddChange("c-2", ChangeType.Normal, configure: part =>
        {
            part.State = ChangeState.Approved;
            part.ApprovalOutcome = ChangeApprovalOutcome.Approved;
            part.ApprovalRequestId = requestId;
            part.ImplementationPlan = Plan;
        });
        harness.AddChange("c-3", ChangeType.Normal, configure: part =>
        {
            part.State = ChangeState.Approved;
            part.ApprovalOutcome = ChangeApprovalOutcome.Approved;
            part.ImplementationPlan = Plan;
        });
        harness.Tickets.Items["c-1"].Alter<ChangePart>(part => part.ImplementationPlan = "Replace the core switch.");

        // Act
        var results = new List<ChangeResult>();

        foreach (var id in new[] { "c-1", "c-2", "c-3" })
        {
            results.Add(await harness.SignIn("riley").Changes.CreateTemplateAsync(id, TestSecurity.User("riley"), TestContext.Current.CancellationToken));
        }

        // Assert
        Assert.All(results, result => Assert.Equal(["Only a change that was approved with the plan it has now can be made a template."], result.Errors));
        Assert.Equal(3, harness.Tickets.Items.Count);
    }

    [Fact]
    public async Task RejectedChange_MakesNoTemplate()
    {
        // Arrange
        var harness = await WithApprovedChangeAsync(ApprovalDecisionKind.Reject);

        // Act
        var made = await harness.SignIn("riley").Changes.CreateTemplateAsync("c-1", TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(made.Succeeded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportedTemplate_IsNotBelieved(bool signedIn)
    {
        // Arrange: a new item from an import, a recipe or a workflow that says it is an approved template.
        var harness = new ChangeHarness().SignIn(signedIn ? "riley" : null);
        var item = Forged("new-1");

        // Act
        await harness.Tickets.Handler.CreatingAsync(new CreateContentContext(item), item.GetOrCreate<ChangePart>());

        // Assert
        var part = item.GetOrCreate<ChangePart>();

        Assert.False(part.IsTemplate);
        Assert.Null(part.TemplateApproval);
        Assert.Equal([signedIn ? "riley-id" : string.Empty], part.PlanWriterIds);
    }

    [Fact]
    public async Task ImportOverAChange_MakesNoTemplateOfIt()
    {
        // Arrange: riley's draft, imported again as an approved template that names others as its writers.
        var harness = await WithDraftAsync("riley");

        // Act
        await harness.SignIn("riley").Tickets.EditAsync("c-1", item =>
        {
            item.Apply(Forged("c-1").GetOrCreate<ChangePart>());

            return Task.FromResult(true);
        }, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var part = harness.Part("c-1");

        Assert.False(part.IsTemplate);
        Assert.Null(part.TemplateApproval);
        Assert.Equal(["riley-id"], part.PlanWriterIds);
    }

    [Fact]
    public async Task ImportOverATemplate_KeepsItWithTheSamePlan_AndEndsItWithAnother()
    {
        // Arrange
        var harness = await WithTemplateAsync();
        var approval = harness.Part("c-1").TemplateApproval;

        // Act: the same plan with a made-up approver, then another plan.
        await ImportAsync(Plan);
        var same = harness.Part("c-1");
        await ImportAsync("Replace the core switch.");
        var other = harness.Part("c-1");

        // Assert: what the site holds counts, not what the import says.
        Assert.True(ChangePlan.IsApprovedTemplate(same));
        Assert.Equal(approval.ApprovedById, same.TemplateApproval.ApprovedById);
        Assert.False(other.IsTemplate);
        Assert.Null(other.TemplateApproval);

        Task ImportAsync(string plan)
            => harness.SignIn("sam").Tickets.EditAsync("c-1", item =>
            {
                item.Apply(Forged("c-1", plan).GetOrCreate<ChangePart>());

                return Task.FromResult(true);
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TemplateFromBeforeTheRule_IsNotUsed()
    {
        // Arrange: a template the site made before it kept who approved it.
        var harness = new ChangeHarness();

        harness.AddChange("c-1", ChangeType.Standard, configure: part =>
        {
            part.IsTemplate = true;
            part.ImplementationPlan = Plan;
        });

        // Act
        var made = await harness.Changes.CreateFromTemplateAsync("c-1", TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["Choose a standard change template."], made.Errors);
    }

    [Fact]
    public async Task PlanFromBeforeTheRule_CantBeApprovedByItsUnknownWriter()
    {
        // Arrange: a draft with a plan and no word of who wrote it, which sam then changes.
        var harness = new ChangeHarness();

        harness.AddChange("c-1", ChangeType.Standard, configure: part => part.ImplementationPlan = Plan);
        await harness.SignIn("sam").PostAsync("c-1", model => model.TestPlan = "Print a page.");

        // Act: riley, who wrote the rest of it.
        var errors = await harness.SignIn("riley").PostAsync("c-1", model => model.IsTemplate = true, _manage, _approve);

        // Assert
        Assert.Single(errors);
        Assert.False(harness.Part("c-1").IsTemplate);
    }

    [Fact]
    public async Task PlanChangedOnAChangeNobodyLoaded_CountsWhoChangedIt()
    {
        // Arrange: riley writes the plan, and code of the site that read the ticket with a query changes it for pat.
        var harness = await WithDraftAsync("riley");
        await harness.SignIn("pat").SaveUnloadedAsync("c-1", part => part.BackoutPlan = "Start it again.");

        // Act
        var errors = await harness.SignIn("pat").PostAsync("c-1", model => model.IsTemplate = true, _approve);

        // Assert
        Assert.Single(errors);
        Assert.Equal(["riley-id", "pat-id"], harness.Part("c-1").PlanWriterIds);
    }

    [Fact]
    public async Task ApprovalWrittenOnAChangeNobodyLoaded_IsNotBelieved()
    {
        // Arrange
        var harness = await WithDraftAsync("riley");

        // Act
        await harness.SignIn("riley").SaveUnloadedAsync("c-1", part =>
        {
            part.IsTemplate = true;
            part.PlanWriterIds = [];
            part.TemplateApproval = new ChangeTemplateApproval { PlanVersion = ChangePlan.VersionOf(part), ApprovedById = "pat-id" };
        });

        // Assert
        Assert.False(harness.Part("c-1").IsTemplate);
        Assert.Null(harness.Part("c-1").TemplateApproval);
        Assert.Equal(["riley-id"], harness.Part("c-1").PlanWriterIds);
    }

    [Fact]
    public async Task TemplateNobodyLoaded_SavedWithItsPlan_StaysOne()
    {
        // Arrange: such as erasing a person's data, which saves tickets it read with a query.
        var harness = await WithTemplateAsync();

        // Act
        await harness.SignIn("sam").SaveUnloadedAsync("c-1", part => part.PlannedStartUtc = ChangeHarness.WindowStart);

        // Assert
        Assert.True(ChangePlan.IsApprovedTemplate(harness.Part("c-1")));
        Assert.Equal(["riley-id"], harness.Part("c-1").PlanWriterIds);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DraftThatChangesBeforeItsApproval_IsNotMadeATemplate(bool typeChanges)
    {
        // Arrange: something else, such as a workflow, changes the new draft as soon as it is created.
        var harness = await WithApprovedChangeAsync();

        harness.SignIn("riley");
        harness.Tickets.Created = item => item.Alter<ChangePart>(part =>
        {
            if (typeChanges)
            {
                part.Type = ChangeType.Normal;
            }
            else
            {
                part.ImplementationPlan = "Replace the core switch.";
            }
        });

        // Act
        var made = await harness.Changes.CreateTemplateAsync("c-1", TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        // Assert
        var draft = Assert.Single(harness.Tickets.Items.Keys, id => id != "c-1");

        Assert.Equal([$"T-{draft} changed while it was being made a template, so it stays a draft."], made.Errors);
        Assert.False(harness.Part(draft).IsTemplate);
        Assert.Null(harness.Part(draft).TemplateApproval);
    }

    [Fact]
    public void PlanVersion_ChangesWithEveryPartOfThePlan()
    {
        // Arrange
        var plans = new[]
        {
            new ChangePart(),
            new ChangePart { Reason = "text" },
            new ChangePart { Impact = "text" },
            new ChangePart { ImplementationPlan = "text" },
            new ChangePart { BackoutPlan = "text" },
            new ChangePart { TestPlan = "text" },
            new ChangePart { RiskAnswers = new() { ["outage"] = "Yes" } },
            new ChangePart { RiskAnswers = new() { ["outage"] = "No" } },
        };

        // Act
        var versions = plans.Select(ChangePlan.VersionOf).ToList();

        // Assert: and with nothing else, such as the order or the case of the answers' keys.
        Assert.Equal(plans.Length, versions.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(
            ChangePlan.VersionOf(new ChangePart { RiskAnswers = new() { ["outage"] = "Yes", ["tested"] = "No" } }),
            ChangePlan.VersionOf(new ChangePart { RiskAnswers = new() { ["Tested"] = "No", ["Outage"] = "Yes" }, PlannedStartUtc = ChangeHarness.WindowStart }));
    }

    private static void SetWindow(CrestApps.OrchardCore.Tickets.Changes.ViewModels.ChangePartEditViewModel model)
    {
        model.PlannedStart = ChangeHarness.WindowStart;
        model.PlannedEnd = ChangeHarness.WindowStart.AddHours(1);
    }

    // A draft a person wrote, saved as its page saves it.
    private static async Task<ChangeHarness> WithDraftAsync(string writer, ChangeType type = ChangeType.Standard)
    {
        var harness = new ChangeHarness();

        harness.AddChange("c-1", type);
        await harness.SignIn(writer).Tickets.EditAsync("c-1", item =>
        {
            item.Alter<ChangePart>(part => part.ImplementationPlan = Plan);

            return Task.FromResult(true);
        }, cancellationToken: TestContext.Current.CancellationToken);

        return harness;
    }

    // A template riley wrote and pat approved.
    private static async Task<ChangeHarness> WithTemplateAsync()
    {
        var harness = await WithDraftAsync("riley");

        Assert.Empty(await harness.SignIn("pat").PostAsync("c-1", model => model.IsTemplate = true, _approve));

        return harness;
    }

    // A normal change riley wrote and submitted, decided by pat, the CAB.
    private static async Task<ChangeHarness> WithApprovedChangeAsync(ApprovalDecisionKind decision = ApprovalDecisionKind.Approve)
    {
        var harness = await WithDraftAsync("riley", ChangeType.Normal);

        harness.Approvals.Directory.People["team-cab-1"] = ["pat"];
        harness.AddPolicy("NormalCab", [ChangeType.Normal], "team-cab-1");

        var submitted = await harness.SignIn("riley").Changes.MoveAsync("c-1", ChangeState.Assessment, TestSecurity.User("riley"), TestContext.Current.CancellationToken);

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        var request = await harness.Approvals.Manager.FindByIdAsync(harness.Part("c-1").ApprovalRequestId, TestContext.Current.CancellationToken);
        var decided = await harness.SignIn("pat").Approvals.Service.DecideAsync(request, TestSecurity.User("pat"), decision, "Seen", TestContext.Current.CancellationToken);

        Assert.True(decided.Succeeded, string.Join(" ", decided.Errors));

        return harness;
    }

    // An item that says someone else wrote its plan and that it is an approved template.
    private static ContentItem Forged(string id, string plan = Plan)
    {
        var item = new ContentItem { ContentItemId = id, ContentType = "Change" };
        var part = new ChangePart { Type = ChangeType.Standard, IsTemplate = true, ImplementationPlan = plan, PlanWriterIds = ["someone-id"] };

        part.TemplateApproval = new ChangeTemplateApproval { PlanVersion = ChangePlan.VersionOf(part), ApprovedById = "nobody-id" };
        item.Apply(part);

        return item;
    }
}
