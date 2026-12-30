using System.Globalization;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Moq;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// The starter designs of the Theme Designer, read from the files of the module.
/// </summary>
internal static class ShippedDesigns
{
    public static StarterDesignFolderProvider CreateProvider(IFileProvider files = null)
    {
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(value => value.ContentRootFileProvider).Returns(files ?? new ModuleFiles(FindModules()));

        return new StarterDesignFolderProvider(
            Options.Create(new ThemeStarterDesignOptions().AddFolder(ThemeDesignerConstants.Features.ThemeDesigner)),
            environment.Object,
            NullLogger<StarterDesignFolderProvider>.Instance,
            Localizer());
    }

    public static Task<IReadOnlyList<ThemeStarterDesign>> ReadAsync()
        => CreateProvider().GetDesignsAsync();

    private static IStringLocalizer<StarterDesignFolderProvider> Localizer()
    {
        var localizer = new Mock<IStringLocalizer<StarterDesignFolderProvider>>();
        localizer.Setup(value => value[It.IsAny<string>(), It.IsAny<object[]>()]).Returns((string text, object[] arguments) => new LocalizedString(text, string.Format(CultureInfo.InvariantCulture, text, arguments)));

        return localizer.Object;
    }

    private static string FindModules()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        return Path.Combine(directory.FullName, "src", "Modules");
    }

    // The host shows the files of a module under Areas and its name.
    private sealed class ModuleFiles : IFileProvider
    {
        private readonly PhysicalFileProvider _files;

        public ModuleFiles(string folder)
        {
            _files = new PhysicalFileProvider(folder);
        }

        public IDirectoryContents GetDirectoryContents(string subpath)
            => _files.GetDirectoryContents(subpath["Areas/".Length..]);

        public IFileInfo GetFileInfo(string subpath)
            => _files.GetFileInfo(subpath["Areas/".Length..]);

        public IChangeToken Watch(string filter)
            => NullChangeToken.Singleton;
    }
}
