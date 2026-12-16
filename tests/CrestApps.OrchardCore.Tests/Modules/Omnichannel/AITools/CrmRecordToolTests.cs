using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.AI;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentFields.Fields;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.AITools;

/// <summary>
/// <c>saveCrmRecord</c> changes a lead or opportunity with the rules its editor applies, which the generic content tool
/// skips: a converted lead is not edited without the permission to correct it, a lead never takes the converted status
/// by hand, and an opportunity takes a stage of its own type with the stage's default probability.
/// </summary>
public sealed class CrmRecordToolTests
{
    private readonly ManagementToolHarness _harness = new();
    private readonly Mock<IContentManager> _contentManager = new();
    private readonly Mock<global::YesSql.ISession> _session = new();
    private readonly List<ContentItem> _published = [];
    private readonly ContentTypeDefinition _leadType;

    public CrmRecordToolTests()
    {
        _leadType = new ContentTypeDefinition(
            "Lead",
            "Lead",
            [
                new ContentTypePartDefinition(OmnichannelConstants.ContentParts.Lead, new ContentPartDefinition(OmnichannelConstants.ContentParts.Lead), new JsonObject()),
                new ContentTypePartDefinition(OmnichannelConstants.ContentParts.OmnichannelContact, new ContentPartDefinition(OmnichannelConstants.ContentParts.OmnichannelContact), new JsonObject()),
            ],
            []);

        _harness.LeadStatuses.Items.Add(new LeadStatus { ItemId = "status-new", Name = "New" });
        _harness.LeadStatuses.Items.Add(new LeadStatus { ItemId = "status-qualified", Name = "Qualified" });
        _harness.LeadStatuses.Items.Add(new LeadStatus { ItemId = "status-converted", Name = "Converted", IsConverted = true });

        _contentManager.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions _) => _harness.ContentItems.GetValueOrDefault(id));
        _contentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(new ContentValidateResult());
        _contentManager.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>()))
            .Callback((ContentItem item) => _published.Add(item))
            .ReturnsAsync(true);

        _harness.Configure = services =>
        {
            var definitions = new Mock<IContentDefinitionManager>();
            definitions.Setup(manager => manager.GetTypeDefinitionAsync("Lead")).ReturnsAsync(_leadType);
            definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync([_leadType]);

            var statuses = new Mock<INamedCatalog<LeadStatus>>();
            statuses.Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>()))
                .Returns(() => ValueTask.FromResult<IReadOnlyCollection<LeadStatus>>(_harness.LeadStatuses.Items.ToList()));
            statuses.Setup(catalog => catalog.FindByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns((string name, CancellationToken _) => ValueTask.FromResult(_harness.LeadStatuses.Items.FirstOrDefault(status => string.Equals(status.Name, name, StringComparison.OrdinalIgnoreCase))));
            statuses.Setup(catalog => catalog.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns((string id, CancellationToken _) => ValueTask.FromResult(_harness.LeadStatuses.Items.FirstOrDefault(status => status.ItemId == id)));

            services.AddSingleton(definitions.Object);
            services.AddSingleton(_contentManager.Object);
            services.AddSingleton(statuses.Object);
            services.AddSingleton(new Mock<INamedCatalog<OpportunityStage>>().Object);
            services.AddSingleton(Options.Create(new OmnichannelCrmOptions { Enabled = true }));
            services.AddSingleton<OmnichannelContentTypeProvider>();
            services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
            services.AddSingleton(_session.Object);
            services.AddScoped<CrmRecordEditRules>();
        };
    }

    [Fact]
    public async Task SaveCrmRecord_ChangesALeadsStatusAndCompanyAndPublishesIt()
    {
        var lead = AddLead("lead-1");

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SaveCrmRecordTool(), _harness.Build(), new Dictionary<string, object>
        {
            ["contentItemId"] = "lead-1",
            ["lead"] = new JsonObject { ["status"] = "Qualified", ["company"] = "Acme" },
        }));

        Assert.Equal("lead-1", result.GetProperty("saved").GetProperty("contentItemId").GetString());
        var part = lead.Get<LeadPart>(nameof(LeadPart));
        Assert.Equal("status-qualified", part.StatusId);
        Assert.Equal("Acme", part.Company?.Text);
        Assert.Single(_published);
    }

    [Fact]
    public async Task SaveCrmRecord_RefusesTheConvertedStatus()
    {
        AddLead("lead-1");

        var result = await AgentToolTestContext.InvokeAsync(new SaveCrmRecordTool(), _harness.Build(), new Dictionary<string, object>
        {
            ["contentItemId"] = "lead-1",
            ["lead"] = new JsonObject { ["status"] = "Converted" },
        });

        Assert.StartsWith("Nothing was saved: Choose one of the listed statuses.", result);
        Assert.Empty(_published);
    }

    [Fact]
    public async Task SaveCrmRecord_RefusesAConvertedLeadWithoutThePermissionToCorrectIt()
    {
        var lead = AddLead("lead-1");
        lead.Alter<LeadPart>(part => part.IsConverted = true);

        var result = await AgentToolTestContext.InvokeAsync(new SaveCrmRecordTool(), _harness.Build(authorize: (permission, _) => permission.Name != OmnichannelConstants.Permissions.EditConvertedLead.Name), new Dictionary<string, object>
        {
            ["contentItemId"] = "lead-1",
            ["name"] = "Renamed",
        });

        Assert.Equal("Nothing was saved: This lead was converted, so it can no longer be edited. Edit the contact it became instead.", result);
        Assert.Empty(_published);
    }

    [Fact]
    public async Task SaveCrmRecord_RefusesACallerWhoMayNotEditTheRecord()
    {
        AddLead("lead-1");

        var result = await AgentToolTestContext.InvokeAsync(new SaveCrmRecordTool(), _harness.Build(authorize: (permission, _) => permission.Name != "EditContent"), new Dictionary<string, object>
        {
            ["contentItemId"] = "lead-1",
            ["name"] = "Renamed",
        });

        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        Assert.Empty(_published);
    }

    [Fact]
    public async Task SaveCrmRecord_WhenAContentRuleRefusesTheChange_UndoesIt()
    {
        AddLead("lead-1");
        var refused = new ContentValidateResult();
        refused.Fail(new System.ComponentModel.DataAnnotations.ValidationResult("The company is required."));
        _contentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(refused);

        var result = await AgentToolTestContext.InvokeAsync(new SaveCrmRecordTool(), _harness.Build(), new Dictionary<string, object>
        {
            ["contentItemId"] = "lead-1",
            ["name"] = "Renamed",
        });

        // What earlier calls of the message saved is written before the change, so the reset takes back only this one.
        Assert.Equal("Nothing was saved: The company is required.", result);
        Assert.Empty(_published);
        Assert.Equal(["SaveChangesAsync", "ResetAsync"], _session.Invocations.Select(invocation => invocation.Method.Name));
    }

    [Fact]
    public async Task SaveCrmRecord_RefusesADraftOfAPublishedRecord_WhenItsTypeKeepsNone()
    {
        AddLead("lead-1");

        var result = await AgentToolTestContext.InvokeAsync(new SaveCrmRecordTool(), _harness.Build(), new Dictionary<string, object>
        {
            ["contentItemId"] = "lead-1",
            ["name"] = "Renamed",
            ["draft"] = true,
        });

        Assert.StartsWith("Nothing was saved: the type 'Lead' keeps no drafts", result, StringComparison.Ordinal);
        _contentManager.Verify(manager => manager.GetAsync(It.IsAny<string>(), It.Is<VersionOptions>(options => options.IsDraftRequired)), Times.Never);
    }

    private ContentItem AddLead(string id)
    {
        var lead = new ContentItem { ContentItemId = id, ContentType = "Lead", DisplayText = "Ana Diaz", Published = true, Latest = true };
        lead.Alter<LeadPart>(part =>
        {
            part.StatusId = "status-new";
            part.Company = new TextField { Text = "Old Co" };
        });
        lead.Alter<OmnichannelContactPart>(_ => { });
        _harness.ContentItems[id] = lead;

        return lead;
    }
}
