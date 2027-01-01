using System.Globalization;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Learning.Commerce.Models;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Core.StoreSetup;
using CrestApps.OrchardCore.Products.Core.Listing;
using CrestApps.OrchardCore.Products.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.Autoroute.Models;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Settings;
using OrchardCore.Title.Models;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Learning.Commerce.StoreSetup;

/// <summary>
/// The setup guide's team seats: a product that gives the buyer's company a number of seats in a course. It is done once a
/// published product gives seats.
/// </summary>
internal sealed class TeamSeatsSetupStep : IStoreSetupStep
{
    /// <summary>
    /// The content type the quick action adds: a pack of seats in a course.
    /// </summary>
    internal const string SeatPackContentType = "CourseSeatPack";

    private const string CourseField = "course";
    private const string SeatsField = "seats";
    private const string PriceField = "price";

    private const int MaximumSeats = 10_000;

    private readonly CourseLookup _courses;
    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISiteService _siteService;
    private readonly ISession _session;

    internal readonly IStringLocalizer S;

    public TeamSeatsSetupStep(
        CourseLookup courses,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager,
        IAuthorizationService authorizationService,
        ISiteService siteService,
        ISession session,
        IStringLocalizer<TeamSeatsSetupStep> stringLocalizer)
    {
        _courses = courses;
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
        _authorizationService = authorizationService;
        _siteService = siteService;
        _session = session;
        S = stringLocalizer;
    }

    public string Name
        => "team-seats";

    public int Order
        => 65;

    public async Task<StoreSetupStepDescription> DescribeAsync(CancellationToken cancellationToken = default)
    {
        var products = await ListSeatProductsAsync(cancellationToken);
        var courses = (await _courses.ListCoursesAsync(SetupCourses.Maximum, cancellationToken)).Where(course => course.Published).ToArray();
        var currency = (await _siteService.GetSettingsAsync<CheckoutSettings>()).Currency;

        return new StoreSetupStepDescription
        {
            Title = S["Sell seats to companies"],
            Description = courses.Length == 0
                ? S["Publish a course first, then add a pack of seats that a company buys for its people."]
                : S["Add a pack of seats in a course. An admin of a business account buys it, and gives the seats to their people or invites them by email."],
            IsOptional = true,
            IsDone = products.Count > 0,
            Status = products.Count == 0 ? null : S.Plural(products.Count, "1 product gives seats.", "{0} products give seats."),
            ActionText = courses.Length == 0 ? null : S["Add the seat pack"],
            Fields = courses.Length == 0
                ? []
                :
                [
                    SetupCourses.Field(CourseField, S["Course"], courses),
                    new StoreSetupField { Name = SeatsField, Label = S["Seats in a pack"], Type = "number", Value = "10", Required = true },
                    new StoreSetupField { Name = PriceField, Label = S["Price of a pack in {0}", currency], Type = "number", Required = true },
                ],
        };
    }

    public async Task<StoreSetupActionResult> RunAsync(StoreSetupActionContext context, CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(context.GetValue(SeatsField), NumberStyles.None, CultureInfo.InvariantCulture, out var seats) || seats is < 1 or > MaximumSeats)
        {
            return StoreSetupActionResult.Failure(S["Enter how many seats a pack has, from 1 to {0}.", MaximumSeats]);
        }

        if (!decimal.TryParse(context.GetValue(PriceField), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var price) || price <= 0)
        {
            return StoreSetupActionResult.Failure(S["Enter a price above zero."]);
        }

        if (await SetupCourses.FindAsync(_courses, _contentManager, context.GetValue(CourseField)) is not { Published: true } course)
        {
            return StoreSetupActionResult.Failure(S["Choose a published course."]);
        }

        // It adds a product, and the content type of seat packs the first time.
        if (!await _authorizationService.AuthorizeAsync(context.User, LearningPermissions.ManageCourses))
        {
            return StoreSetupActionResult.Failure(S["You need the 'Manage courses' permission to sell seats."]);
        }

        await EnsureTypeAsync();

        var pack = await _contentManager.NewAsync(SeatPackContentType);
        var title = S["{0}: {1} seats", course.DisplayText, seats].Value;

        pack.DisplayText = title;
        pack.Alter<TitlePart>(part => part.Title = title);
        pack.Alter<LearningProductPart>(part => part.Grants = [new LearningProductGrant { Kind = LearningProductGrantKind.Seats, TargetId = course.ContentItemId, Seats = seats }]);

        var currency = (await _siteService.GetSettingsAsync<CheckoutSettings>()).Currency;
        pack.Alter<ProductPart>(part =>
        {
            part.Price = price;
            part.Currency = currency;
        });
        await _contentManager.CreateAsync(pack, VersionOptions.Published);

        return StoreSetupActionResult.Success(S["'{0}' is on sale, with your other products.", title]);
    }

    private async Task<IReadOnlyList<ContentItem>> ListSeatProductsAsync(CancellationToken cancellationToken)
    {
        var types = (await _contentDefinitionManager.ListTypeDefinitionsAsync())
            .Where(type => type.Parts.Any(part => part.PartDefinition?.Name == nameof(LearningProductPart)))
            .Select(type => type.Name)
            .ToArray();

        if (types.Length == 0)
        {
            return [];
        }

        var items = await _session.Query<ContentItem, ContentItemIndex>(index => index.ContentType.IsIn(types) && index.Published)
            .OrderByDescending(index => index.PublishedUtc)
            .Take(SetupCourses.Maximum)
            .ListAsync(cancellationToken);

        return items.Where(item => item.Get<LearningProductPart>(nameof(LearningProductPart))?.Grants.Any(grant => grant.Kind == LearningProductGrantKind.Seats) == true).ToArray();
    }

    private async Task EnsureTypeAsync()
    {
        if (await _contentDefinitionManager.GetTypeDefinitionAsync(SeatPackContentType) is not null)
        {
            return;
        }

        await _contentDefinitionManager.AlterTypeDefinitionAsync(SeatPackContentType, type => type
            .WithDisplayName("Course seat pack")
            .Creatable()
            .Listable()
            .Draftable()
            .Versionable()
            .WithPart(nameof(TitlePart), part => part.WithPosition("0"))
            .WithPart(nameof(AutoroutePart), part => part
                .WithPosition("1")
                .WithSettings(new AutoroutePartSettings
                {
                    AllowCustomPath = true,
                    Pattern = "products/{{ ContentItem | display_text | slugify }}",
                }))
            .WithPart(nameof(ProductPart), part => part
                .WithPosition("2")
                .WithSettings(new ProductPartSettings
                {
                    Type = ProductType.Service,
                    SalesMode = ProductSalesMode.Purchasable,
                    PriceDisplay = ProductPriceDisplay.Show,
                })
                .WithSettings(new ProductPageSettings { ShowDetails = true }))
            .WithPart(nameof(LearningProductPart), part => part.WithPosition("3"))
            .WithPart("HtmlBodyPart", part => part
                .WithPosition("4")
                .WithDisplayName("Description")));
    }
}
