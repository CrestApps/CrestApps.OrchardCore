using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Core.StoreSetup;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Contents;
using OrchardCore.Settings;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Learning.Certifications.StoreSetup;

/// <summary>
/// The setup guide's certificate: whoever completes a course gets a numbered certificate with a page that verifies it. It is
/// done once a path that issues certificates asks for a course. A course package reports its own result in the learner's
/// browser, which certification doesn't count unless its item says so, so the step asks for that decision too.
/// </summary>
internal sealed class CourseCertificateSetupStep : IStoreSetupStep
{
    private const string CourseField = "course";
    private const string NameField = "name";
    private const string IssuerField = "issuer";
    private const string MonthsField = "months";
    private const string PackagesField = "packages";

    private const string CountPackages = "count";
    private const string IgnorePackages = "ignore";

    private const int NameLength = 255;

    private readonly ICertificationPathService _paths;
    private readonly ICertificationManager _certifications;
    private readonly CourseLookup _courses;
    private readonly IContentManager _contentManager;
    private readonly ISession _session;
    private readonly ISiteService _siteService;
    private readonly IAuthorizationService _authorizationService;
    private readonly CourseItemKindOptions _kinds;
    private readonly LinkGenerator _linkGenerator;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public CourseCertificateSetupStep(
        ICertificationPathService paths,
        ICertificationManager certifications,
        CourseLookup courses,
        IContentManager contentManager,
        ISession session,
        ISiteService siteService,
        IAuthorizationService authorizationService,
        IOptions<CourseItemKindOptions> kinds,
        LinkGenerator linkGenerator,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<CourseCertificateSetupStep> stringLocalizer)
    {
        _paths = paths;
        _certifications = certifications;
        _courses = courses;
        _contentManager = contentManager;
        _session = session;
        _siteService = siteService;
        _authorizationService = authorizationService;
        _kinds = kinds.Value;
        _linkGenerator = linkGenerator;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public string Name
        => "course-certificate";

    public int Order
        => 53;

    public async Task<StoreSetupStepDescription> DescribeAsync(CancellationToken cancellationToken = default)
    {
        var covered = (await _paths.ListAsync(cancellationToken))
            .Where(path => path.Enabled)
            .SelectMany(path => path.InitialRequirements)
            .Where(requirement => requirement.Kind == CertificationsConstants.RequirementKinds.CourseCompleted)
            .Select(requirement => requirement.TargetId)
            .ToHashSet(StringComparer.Ordinal);
        var courses = await _courses.ListCoursesAsync(SetupCourses.Maximum, cancellationToken);
        var open = courses.Where(course => !covered.Contains(course.ContentItemId)).ToArray();

        return new StoreSetupStepDescription
        {
            Title = S["Give a certificate"],
            Description = courses.Count == 0
                ? S["Add your first course, then choose the certificate people get for completing it."]
                : S["Whoever completes the course gets a certificate with a number, as a PDF, and anyone they show it to can check it on your site."],
            IsDone = covered.Count > 0,
            Status = covered.Count == 0 ? null : S.Plural(covered.Count, "1 course gives a certificate.", "{0} courses give a certificate."),
            Url = covered.Count == 0 ? null : _linkGenerator.GetPathByName(_httpContextAccessor.HttpContext, "Certifications", values: null),
            UrlText = S["Certifications"],
            ActionText = open.Length == 0 ? null : S["Add the certificate"],
            Fields = open.Length == 0 ? [] : await FieldsAsync(open),
        };
    }

    public async Task<StoreSetupActionResult> RunAsync(StoreSetupActionContext context, CancellationToken cancellationToken = default)
    {
        if (!await _authorizationService.AuthorizeAsync(context.User, SkillsPermissions.ManageSkills))
        {
            return StoreSetupActionResult.Failure(S["You need the 'Manage skills and certifications' permission to add a certificate."]);
        }

        if (await SetupCourses.FindAsync(_courses, _contentManager, context.GetValue(CourseField)) is not { } course)
        {
            return StoreSetupActionResult.Failure(S["Choose a course."]);
        }

        int? months = null;

        if (context.GetValue(MonthsField) is { } entered)
        {
            if (!int.TryParse(entered, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value is < 1 or > 1200)
            {
                return StoreSetupActionResult.Failure(S["Enter how many whole months the certificate is valid for, or leave it empty."]);
            }

            months = value;
        }

        var packages = await ListPackagesAsync(course);
        var countPackages = packages.Count > 0 && context.GetValue(PackagesField) == CountPackages;

        if (countPackages && await RefuseToChangeAsync(context.User, packages) is { } refusal)
        {
            return StoreSetupActionResult.Failure(refusal);
        }

        var name = context.GetValue(NameField) ?? course.DisplayText;
        var certification = await _certifications.NewAsync(cancellationToken: cancellationToken);

        certification.Name = name.Length > NameLength ? name[..NameLength] : name;
        certification.Issuer = context.GetValue(IssuerField) ?? (await _siteService.GetSiteSettingsAsync()).SiteName;
        certification.ValidityMonths = months;
        certification.Enabled = true;
        certification.GenerateNumbers = true;
        certification.CertificateTemplateId = (await _session.QueryIndex<ContentItemIndex>(index => index.ContentType == SkillsConstants.CertificateTemplateContentType && index.Published)
            .OrderBy(index => index.CreatedUtc)
            .FirstOrDefaultAsync(cancellationToken))?.ContentItemId;

        var validation = await _certifications.ValidateAsync(certification, cancellationToken);

        if (!validation.Succeeded)
        {
            return StoreSetupActionResult.Failure(new LocalizedString("InvalidCertification", validation.Errors[0].ErrorMessage));
        }

        await _certifications.CreateAsync(certification, cancellationToken);

        var saved = await _paths.SaveAsync(new CertificationPath
        {
            CertificationId = certification.ItemId,
            InitialRequirements = [new CertificationRequirement { Kind = CertificationsConstants.RequirementKinds.CourseCompleted, TargetId = course.ContentItemId }],
        }, cancellationToken);

        if (!saved.Succeeded)
        {
            return StoreSetupActionResult.Failure(new LocalizedString("InvalidPath", saved.Errors[0]));
        }

        if (packages.Count > 0 && !countPackages)
        {
            return StoreSetupActionResult.Success(S["People who complete '{0}' get the certificate '{1}', unless the completion rests on what a course package reports.", course.DisplayText, certification.Name]);
        }

        foreach (var package in packages)
        {
            var draft = await _contentManager.GetAsync(package.ContentItemId, VersionOptions.DraftRequired);

            draft.Alter<CourseItemPart>(part => part.AllowSelfReported = true);
            await _contentManager.UpdateAsync(draft);
            await _contentManager.PublishAsync(draft);
        }

        return StoreSetupActionResult.Success(S["People who complete '{0}' get the certificate '{1}'.", course.DisplayText, certification.Name]);
    }

    private async Task<IReadOnlyList<StoreSetupField>> FieldsAsync(IReadOnlyList<ContentItem> courses)
    {
        var fields = new List<StoreSetupField>
        {
            SetupCourses.Field(CourseField, S["Course"], courses),
            new() { Name = NameField, Label = S["Name on the certificate (optional)"], Hint = S["What the person has earned. Leave it empty to use the course's title."] },
            new() { Name = IssuerField, Label = S["Issued by"], Value = (await _siteService.GetSiteSettingsAsync()).SiteName, Required = true },
            new() { Name = MonthsField, Label = S["Valid for (months, optional)"], Type = "number", Hint = S["Leave it empty for a certificate that never expires."] },
        };

        if (_kinds.Kinds.Any(kind => kind.CompletionModes.Contains(CompletionModes.PackageReported)))
        {
            fields.Add(new StoreSetupField
            {
                Name = PackagesField,
                Label = S["When a course package reports the result"],
                Type = "select",
                Required = true,
                Value = CountPackages,
                Options =
                [
                    new(CountPackages, S["Give the certificate"]),
                    new(IgnorePackages, S["Don't give the certificate"]),
                ],
                Hint = S["A package reports its result from the learner's browser, where someone with the skill can change it. Choose not to give the certificate when it must stand up to an audit, and add a quiz or a class to the course instead."],
            });
        }

        return fields;
    }

    /// <summary>
    /// Lists the required items of a course whose result a package reports from the browser, and that don't count toward a
    /// certification yet.
    /// </summary>
    private async Task<IReadOnlyList<ContentItem>> ListPackagesAsync(ContentItem course)
    {
        var ids = course.Get<CourseOutlinePart>(nameof(CourseOutlinePart))?.Sections
            .SelectMany(section => section.Items)
            .Where(item => item.Required && !string.IsNullOrEmpty(item.ContentItemId))
            .Select(item => item.ContentItemId)
            .Distinct(StringComparer.Ordinal)
            .ToArray() ?? [];

        if (ids.Length == 0)
        {
            return [];
        }

        return [.. (await _contentManager.GetAsync(ids, VersionOptions.Latest)).Where(IsUncountedPackage)];
    }

    private bool IsUncountedPackage(ContentItem item)
        => item.Get<CourseItemPart>(nameof(CourseItemPart)) is { AllowSelfReported: false } part
            && _kinds.Find(part.Kind)?.CompletionModes.Contains(CompletionModes.PackageReported) == true;

    private async Task<LocalizedString> RefuseToChangeAsync(ClaimsPrincipal user, IReadOnlyList<ContentItem> items)
    {
        foreach (var item in items)
        {
            if (!await _authorizationService.AuthorizeAsync(user, CommonPermissions.PublishContent, item))
            {
                return S["You don't have permission to change '{0}', so its result can't count toward the certificate.", item.DisplayText];
            }

            // Publishing the choice would publish the other changes of the draft too.
            if (!item.Published)
            {
                return S["'{0}' has changes that aren't published yet. Publish or discard them, then add the certificate.", item.DisplayText];
            }
        }

        return null;
    }
}
