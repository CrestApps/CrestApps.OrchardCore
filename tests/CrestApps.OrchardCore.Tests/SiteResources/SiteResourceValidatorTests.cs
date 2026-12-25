using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Services;
using CrestApps.OrchardCore.Tests.AgenticCommerce;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Tests.SiteResources;

public sealed class SiteResourceValidatorTests
{
    [Fact]
    public void Validate_AWellFormedResource_HasNoError()
    {
        // Act
        var errors = CreateValidator().Validate(Resource("brand"), []);

        // Assert
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("-starts-with-dash")]
    [InlineData("slash/name")]
    public void Validate_AnInvalidName_IsRejected(string name)
    {
        // Act
        var errors = CreateValidator().Validate(Resource(name), []);

        // Assert
        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(SiteResource.Name)));
    }

    [Fact]
    public void Validate_ANameAnotherResourceUses_IsRejectedWhateverItsCase()
    {
        // Act
        var errors = CreateValidator().Validate(Resource("brand", "1"), [Resource("BRAND", "2")]);

        // Assert
        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(SiteResource.Name)));
    }

    [Fact]
    public void Validate_TheResourcesOwnName_IsAccepted()
    {
        // Act
        var errors = CreateValidator().Validate(Resource("brand", "1"), [Resource("brand", "1")]);

        // Assert
        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_ANameAModuleDefines_IsRejected()
    {
        // Arrange
        var manifest = new ResourceManifest();
        manifest.DefineStyle("bootstrap").SetUrl("/bootstrap.css");

        // Act
        var errors = CreateValidator(manifest).Validate(Resource("Bootstrap"), []);

        // Assert
        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(SiteResource.Name)));
    }

    [Fact]
    public void Validate_NoContentOrADependencyOnItself_IsRejected()
    {
        // Arrange
        var resource = Resource("brand");
        resource.Content = " ";
        resource.Dependencies = ["Brand"];

        // Act
        var errors = CreateValidator().Validate(resource, []);

        // Assert
        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(SiteResource.Content)));
        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(SiteResource.Dependencies)));
    }

    /// <summary>
    /// The resource manager refuses a loop of dependencies, so every page that loads one of its resources would fail.
    /// </summary>
    [Theory]
    [InlineData("layout")]
    [InlineData("Layout:1.0")]
    [InlineData("buttons")]
    public void Validate_ADependencyThatLeadsBackToTheResource_IsRejected(string dependency)
    {
        // Arrange: "layout" needs "brand" itself, and "buttons" needs it through "layout".
        var resource = Resource("brand", "1", dependency);
        SiteResource[] stored =
        [
            Resource("brand", "1"),
            Resource("layout", "2", "jQuery", "BRAND"),
            Resource("buttons", "3", "layout"),
        ];

        // Act
        var errors = CreateValidator().Validate(resource, stored);

        // Assert
        var error = Assert.Single(errors);
        Assert.Contains(nameof(SiteResource.Dependencies), error.MemberNames);
    }

    [Fact]
    public void Validate_DependenciesThatDoNotLeadBack_AreAccepted()
    {
        // Arrange: the stored copy of "brand" still needs "layout", which the edit removes. A script named like a
        // stylesheet's dependency is another resource to the resource manager.
        var resource = Resource("brand", "1", "reset", "jQuery");
        var script = Resource("reset", "4", "brand");
        script.Type = SiteResourceType.Script;
        SiteResource[] stored =
        [
            Resource("brand", "1", "layout"),
            Resource("layout", "2", "reset"),
            Resource("buttons", "3", "brand"),
            script,
        ];

        // Act
        var errors = CreateValidator().Validate(resource, stored);

        // Assert
        Assert.Empty(errors);
    }

    private static SiteResource Resource(string name, string itemId = "1", params string[] dependencies)
        => new()
        {
            ItemId = itemId,
            Name = name,
            Content = "body { margin: 0; }",
            Dependencies = [.. dependencies],
        };

    private static SiteResourceValidator CreateValidator(params ResourceManifest[] manifests)
    {
        var options = new ResourceManagementOptions();

        foreach (var manifest in manifests)
        {
            options.ResourceManifests.Add(manifest);
        }

        return new SiteResourceValidator(
            new InMemoryDocumentManager<DictionaryDocument<SiteResource>>(),
            Options.Create(options),
            new PassThroughStringLocalizer<SiteResourceValidator>());
    }

    private sealed class PassThroughStringLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
