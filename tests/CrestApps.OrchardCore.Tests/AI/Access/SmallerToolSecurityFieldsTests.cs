using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.AI.Chat.Drivers;
using CrestApps.OrchardCore.AI.Chat.ViewModels;
using CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using CrestApps.OrchardCore.AI.Workflows.Tools;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The smaller fields of the tool access rules: tools an AG-UI client declares, the folder of FTP and SFTP resources,
/// and the floor of workflow tools.
/// </summary>
public sealed class SmallerToolSecurityFieldsTests
{
    [Fact]
    public async Task AChatProfile_AllowsClientTools_OnlyWhenTheBoxIsTicked()
    {
        // Arrange
        var profile = new AIProfile { ItemId = "p1", Name = "support", Type = AIProfileType.Chat };

        // Act
        await new AIProfileClientToolsDisplayDriver().UpdateAsync(profile, PostedFormUpdateModel.CreateContext(new AIClientToolsViewModel { AllowClientTools = true }));

        // Assert
        Assert.True(profile.TryGetSettings<AIClientToolSettings>(out var settings));
        Assert.True(settings.AllowClientTools);
    }

    [Fact]
    public async Task AProfileThatIsNotAChat_NeverAllowsClientTools()
    {
        // Arrange
        var profile = new AIProfile { ItemId = "p1", Name = "summarizer", Type = AIProfileType.Utility };
        profile.AlterSettings<AIClientToolSettings>(settings => settings.AllowClientTools = true);

        // Act
        await new AIProfileClientToolsDisplayDriver().UpdateAsync(profile, PostedFormUpdateModel.CreateContext(new AIClientToolsViewModel { AllowClientTools = true }));

        // Assert
        Assert.True(profile.TryGetSettings<AIClientToolSettings>(out var settings));
        Assert.False(settings.AllowClientTools);
    }

    [Fact]
    public async Task AProfileTemplate_CarriesTheChoiceToItsProfiles()
    {
        // Arrange
        var template = new AIProfileTemplate { ItemId = "t1", Name = "support", Source = AITemplateSources.Profile };

        // Act
        await new AIProfileTemplateClientToolsDisplayDriver().UpdateAsync(template, PostedFormUpdateModel.CreateContext(new AIClientToolsViewModel { AllowClientTools = true }));

        // Assert
        Assert.True(template.TryGet<AIClientToolSettings>(out var settings));
        Assert.True(settings.AllowClientTools);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    [InlineData("/", null)]
    [InlineData("public/reports", "/public/reports")]
    [InlineData("\\public\\reports\\", "/public/reports")]
    [InlineData("//public//reports", "/public/reports")]
    public void TheFolderOfARemoteResource_IsNormalized(string posted, string expected)
    {
        // Arrange
        var context = PostedFormUpdateModel.CreateContext(new RemoteResourceFolderViewModel());

        // Act
        var folder = RemoteResourceFolder.Apply(context, new RemoteResourceFolderViewModel { RootPath = posted }, string.Empty, new PassThroughStringLocalizer<SmallerToolSecurityFieldsTests>());

        // Assert
        Assert.Equal(expected, folder);
        Assert.True(context.Updater.ModelState.IsValid);
    }

    [Theory]
    [InlineData("/public/../secret")]
    [InlineData("/public/ . /secret")]
    [InlineData("..")]
    public void AFolderThatClimbsOutOfItself_IsRefused(string posted)
    {
        // Arrange
        var context = PostedFormUpdateModel.CreateContext(new RemoteResourceFolderViewModel());

        // Act
        var folder = RemoteResourceFolder.Apply(context, new RemoteResourceFolderViewModel { RootPath = posted }, string.Empty, new PassThroughStringLocalizer<SmallerToolSecurityFieldsTests>());

        // Assert
        Assert.Null(folder);
        Assert.False(context.Updater.ModelState.IsValid);
    }

    [Fact]
    public void WorkflowTools_ChangeDataAtLeast_AndAreNeverOpenToAnyone()
    {
        // Arrange
        var services = new ServiceCollection();
        new WorkflowToolInstancesStartup(new PassThroughStringLocalizer<WorkflowToolInstancesStartup>()).ConfigureServices(services);

        // Act
        var access = services.BuildServiceProvider().GetRequiredService<IOptions<AIOptions>>().Value.GetToolInstanceSourceAccess(WorkflowToolConstants.SourceName);

        // Assert
        Assert.Equal(AIToolKind.Write, access.MinimumKind);
        Assert.False(access.AllowsAnyone);
        Assert.False(access.IsAnyoneAllowed(AIToolKind.Write));
    }
}
