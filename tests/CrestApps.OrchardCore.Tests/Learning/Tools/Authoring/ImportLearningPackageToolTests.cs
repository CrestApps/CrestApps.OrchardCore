using AIToolsStartup = CrestApps.OrchardCore.Learning.Packages.AIToolsStartup;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.FileStorage;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Packages;
using CrestApps.OrchardCore.Learning.Packages.AITools;
using CrestApps.OrchardCore.Learning.Packages.Core.Services;
using CrestApps.OrchardCore.Learning.Packages.Models;
using CrestApps.OrchardCore.Learning.Packages.Services;
using CrestApps.OrchardCore.Tests.Learning.Scorm;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.FileStorage;
using OrchardCore.Media;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Authoring;

/// <summary>
/// importLearningPackage imports a package from the media library into a package course item as its Upload package page
/// does: with Import learning packages, Edit content and the file's media permissions, the importer's checks, and a draft
/// of the item.
/// </summary>
public sealed class ImportLearningPackageToolTests
{
    private static readonly string _import = LearningPackagesPermissions.ImportLearningPackages.Name;
    private static readonly string _edit = CommonPermissions.EditContent.Name;

    [Fact]
    public async Task ImportLearningPackage_ImportsAMediaLibraryPackageIntoTheItemsDraft_AndRefusesWhatIsNotAPackage()
    {
        // Arrange
        using var temp = new TestTempDirectoryProvider();
        var files = new InMemoryPackageFiles();
        var media = new Mock<IMediaFileStore>();
        media.Setup(store => store.GetFileInfoAsync("courses/safety.zip")).ReturnsAsync(Entry("safety.zip", 2048));
        media.Setup(store => store.GetFileInfoAsync("courses/notes.txt")).ReturnsAsync(Entry("notes.txt", 10));
        media.Setup(store => store.GetFileStreamAsync(It.Is<IFileStoreEntry>(entry => entry.Name == "safety.zip"))).ReturnsAsync(() => PackageZip.SingleScoPackage());
        var kit = await AuthoringTestKit.CreateAsync(services =>
        {
            services.AddSingleton<ITempDirectoryProvider>(temp);
            services.AddSingleton<IProtectedFileStore<LearningPackageFiles>>(files);
            services.Configure<LearningPackageOptions>(_ => { });
            services.AddScoped<LearningPackageImporter>();
            services.AddScoped<PackageImportErrorText>();
            services.AddScoped<LearningPackageItemImport>();
            services.AddSingleton(media.Object);
        });
        await using var _ = kit.Harness;
        var package = new ContentItem { ContentItemId = "pkg1", ContentItemVersionId = "pkg1-v1", ContentType = "PackageLesson", DisplayText = "Ladder safety", Published = true, Latest = true };
        package.Alter<LearningPackagePart>(_ => { });
        package.Alter<CourseItemPart>(part => part.Kind = "Package");
        await kit.StoreAsync(package);
        var author = User("author", _import, _edit, MediaPermissions.ManageMedia.Name, MediaPermissions.ManageMediaFolder.Name);

        // Act
        var anonymous = await InvokeAsync(kit.Harness, new ImportLearningPackageTool(), Anonymous, new() { ["itemId"] = "pkg1", ["mediaPath"] = "courses/safety.zip" });
        var lacking = await InvokeAsync(kit.Harness, new ImportLearningPackageTool(), User("eve", _edit), new() { ["itemId"] = "pkg1", ["mediaPath"] = "courses/safety.zip" });
        var noMedia = await InvokeAsync(kit.Harness, new ImportLearningPackageTool(), User("eve", _import, _edit), new() { ["itemId"] = "pkg1", ["mediaPath"] = "courses/safety.zip" });
        var noFolder = await InvokeAsync(kit.Harness, new ImportLearningPackageTool(), User("eve", _import, _edit, MediaPermissions.ManageMedia.Name), new() { ["itemId"] = "pkg1", ["mediaPath"] = "courses/safety.zip" });
        var notAnItem = await InvokeAsync(kit.Harness, new ImportLearningPackageTool(), author, new() { ["itemId"] = "course1", ["mediaPath"] = "courses/safety.zip" });
        var notAZip = await InvokeAsync(kit.Harness, new ImportLearningPackageTool(), author, new() { ["itemId"] = "pkg1", ["mediaPath"] = "courses/notes.txt" });
        var missing = await InvokeAsync(kit.Harness, new ImportLearningPackageTool(), author, new() { ["itemId"] = "pkg1", ["mediaPath"] = "courses/none.zip" });
        var imported = Parse(await InvokeAsync(kit.Harness, new ImportLearningPackageTool(), author, new() { ["itemId"] = "pkg1", ["mediaPath"] = "/courses/safety.zip" }));
        var part = kit.Items["pkg1"].Get<LearningPackagePart>(nameof(LearningPackagePart));

        // Assert
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
        Assert.Equal(LearningToolBase.Denied(LearningPackagesPermissions.ImportLearningPackages), lacking);
        Assert.Equal("Nothing was imported: the user isn't allowed to use the media file 'courses/safety.zip'.", noMedia);
        Assert.Equal(noMedia, noFolder);
        Assert.StartsWith("Nothing was imported: 'course1' is not a package course item", Assert.IsType<string>(notAnItem), StringComparison.Ordinal);
        Assert.Equal("Nothing was imported: a package is a .zip file.", notAZip);
        Assert.StartsWith("Nothing was imported: 'courses/none.zip' is not a file", Assert.IsType<string>(missing), StringComparison.Ordinal);
        Assert.StartsWith("The package was imported into the item's draft", imported.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(["pkg1"], kit.DraftIds);
        Assert.Equal("safety.zip", part.FileName);
        Assert.Equal("author", part.ImportedBy);
        Assert.Single(files.Stored);
    }

    [Fact]
    public void Startup_RegistersTheToolOnTheScormFeature_BehindTheAIAgentFeature()
    {
        // Act
        var tools = GetTools(typeof(AIToolsStartup));
        var features = GetFeatures(typeof(AIToolsStartup));

        // Assert
        var tool = Assert.Single(tools);
        Assert.Equal(ImportLearningPackageTool.TheName, tool.Key);
        Assert.True(tool.Value.IsSelectable());
        Assert.False(tool.Value.RequiresApproval);
        Assert.Equal("Learning", tool.Value.Category);
        Assert.Equal(PackagesConstants.Features.Scorm, features.Feature);
        Assert.Contains(AIFeatureIds.Agent, features.Required);
    }

    private static IFileStoreEntry Entry(string name, long length)
        => Mock.Of<IFileStoreEntry>(entry => entry.Name == name && entry.Length == length && entry.IsDirectory == false && entry.Path == "courses/" + name);
}
