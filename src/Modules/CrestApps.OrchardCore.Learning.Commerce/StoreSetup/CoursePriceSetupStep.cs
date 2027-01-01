using System.Globalization;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Core.StoreSetup;
using CrestApps.OrchardCore.Products.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Learning.Commerce.StoreSetup;

/// <summary>
/// The setup guide's price: puts a price on a course, so its page and the catalog sell it. It is done once a published
/// course has one.
/// </summary>
internal sealed class CoursePriceSetupStep : IStoreSetupStep
{
    private const string CourseField = "course";
    private const string PriceField = "price";

    private readonly CourseLookup _courses;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISiteService _siteService;
    private readonly LinkGenerator _linkGenerator;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public CoursePriceSetupStep(
        CourseLookup courses,
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        ISiteService siteService,
        LinkGenerator linkGenerator,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<CoursePriceSetupStep> stringLocalizer)
    {
        _courses = courses;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _siteService = siteService;
        _linkGenerator = linkGenerator;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public string Name
        => "course-price";

    public int Order
        => 52;

    public async Task<StoreSetupStepDescription> DescribeAsync(CancellationToken cancellationToken = default)
    {
        var courses = await _courses.ListCoursesAsync(SetupCourses.Maximum, cancellationToken);
        var priced = courses.FirstOrDefault(course => course.Published && GetPrice(course) > 0);
        var open = courses.Where(course => GetPrice(course) is null or <= 0).ToArray();
        var currency = (await _siteService.GetSettingsAsync<CheckoutSettings>()).Currency;

        return new StoreSetupStepDescription
        {
            Title = S["Price your course"],
            Description = courses.Count == 0
                ? S["Add your first course, then give it a price here."]
                : S["A course with a price shows it on its page, with a button that puts it in the cart. Who pays is enrolled at once. A course without a price isn't for sale."],
            IsDone = priced is not null,
            Status = priced is null ? null : S["'{0}' costs {1} {2}.", priced.DisplayText, GetPrice(priced).Value.ToString("N2", CultureInfo.CurrentCulture), priced.Get<ProductPart>(nameof(ProductPart)).Currency ?? currency],
            Url = priced is null
                ? null
                : _linkGenerator.GetPathByRouteValues(_httpContextAccessor.HttpContext, routeName: null, new { area = "OrchardCore.Contents", controller = "Admin", action = "Edit", contentItemId = priced.ContentItemId }),
            UrlText = S["Open the course"],
            ActionText = open.Length == 0 ? null : S["Set the price"],
            Fields = open.Length == 0
                ? []
                :
                [
                    SetupCourses.Field(CourseField, S["Course"], open),
                    new StoreSetupField { Name = PriceField, Label = S["Price in {0}", currency], Type = "number", Required = true, Hint = S["Before tax, unless your prices include it."] },
                ],
        };
    }

    public async Task<StoreSetupActionResult> RunAsync(StoreSetupActionContext context, CancellationToken cancellationToken = default)
    {
        if (!decimal.TryParse(context.GetValue(PriceField), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var price) || price <= 0)
        {
            return StoreSetupActionResult.Failure(S["Enter a price above zero."]);
        }

        if (await SetupCourses.FindAsync(_courses, _contentManager, context.GetValue(CourseField)) is not { } course)
        {
            return StoreSetupActionResult.Failure(S["Choose a course."]);
        }

        if (!await _authorizationService.AuthorizeAsync(context.User, CommonPermissions.PublishContent, course))
        {
            return StoreSetupActionResult.Failure(S["You don't have permission to change this course."]);
        }

        // Publishing the price would publish the other changes of the draft too.
        var hasPublishedVersion = course.Published || await _contentManager.HasPublishedVersionAsync(course);

        if (hasPublishedVersion && !course.Published)
        {
            return StoreSetupActionResult.Failure(S["'{0}' has changes that aren't published yet. Publish or discard them, then set the price.", course.DisplayText]);
        }

        var currency = (await _siteService.GetSettingsAsync<CheckoutSettings>()).Currency;
        var draft = await _contentManager.GetAsync(course.ContentItemId, VersionOptions.DraftRequired);

        draft.Alter<ProductPart>(part =>
        {
            part.Price = price;
            part.Currency = currency;
        });
        await _contentManager.UpdateAsync(draft);

        if (!hasPublishedVersion)
        {
            await _contentManager.SaveDraftAsync(draft);

            return StoreSetupActionResult.Success(S["The price of '{0}' is set. It goes on sale once you publish it.", course.DisplayText]);
        }

        await _contentManager.PublishAsync(draft);

        return StoreSetupActionResult.Success(S["'{0}' is on sale.", course.DisplayText]);
    }

    private static decimal? GetPrice(ContentItem course)
        => course.Get<ProductPart>(nameof(ProductPart))?.Price;
}
