using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Packages.Core.Services;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.Learning.Packages.Services;

/// <summary>
/// Starts a course from a SCORM or cmi5 package: the package becomes a learning package item with the title in its
/// manifest.
/// </summary>
internal sealed class PackageCourseFileImporter : ICourseFileImporter
{
    private readonly LearningPackageImporter _importer;
    private readonly PackageImportErrorText _errorText;
    private readonly PackageContentHostProvider _contentHost;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly LearningPackageOptions _options;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public PackageCourseFileImporter(
        LearningPackageImporter importer,
        PackageImportErrorText errorText,
        PackageContentHostProvider contentHost,
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        IOptions<LearningPackageOptions> options,
        IClock clock,
        IStringLocalizer<PackageCourseFileImporter> stringLocalizer)
    {
        _importer = importer;
        _errorText = errorText;
        _contentHost = contentHost;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _options = options.Value;
        _clock = clock;
        S = stringLocalizer;
    }

    public string AcceptedExtensions => ".zip";

    public LocalizedString Label => S["Learning package (optional)"];

    public LocalizedString Hint => _options.AcceptCmi5
        ? S["A SCORM 1.2, SCORM 2004 or cmi5 package as a .zip file of at most {0} MB, such as one from Articulate or iSpring.", _options.MaxUploadBytes / (1024 * 1024)]
        : S["A SCORM 1.2 or SCORM 2004 package as a .zip file of at most {0} MB, such as one from Articulate or iSpring.", _options.MaxUploadBytes / (1024 * 1024)];

    public Task<bool> CanImportAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => _authorizationService.AuthorizeAsync(user, LearningPackagesPermissions.ImportLearningPackages);

    public async Task<CourseFileImport> ImportAsync(string fileName, Stream content, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var result = await _importer.ImportAsync(fileName, content, cancellationToken);

        if (!result.Succeeded)
        {
            return CourseFileImport.Refuse(_errorText.Get(result));
        }

        var item = await _contentManager.NewAsync(PackagesConstants.ContentTypes.Package);
        var title = result.Cmi5?.Title ?? result.Manifest?.Title;

        item.DisplayText = title;
        item.Alter<TitlePart>(part => part.Title = title);
        result.ApplyTo(item, fileName, user.FindFirstValue(ClaimTypes.NameIdentifier), _clock.UtcNow);

        return new CourseFileImport
        {
            Item = item,

            // Articulate's SCORM Driver runs in several frames, which only the package content host lets reach each other.
            Warning = result.UsesScormDriver && await _contentHost.GetOriginAsync() is null
                ? S["Its package runs in several frames and shows a blank page until a package content host is set under 'Settings', 'Learning packages'."]
                : null,
        };
    }
}
