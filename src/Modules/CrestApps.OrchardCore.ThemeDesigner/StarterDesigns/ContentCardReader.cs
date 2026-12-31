using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Core.Contents;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.ContentManagement.Routing;
using OrchardCore.ContentManagement.Utilities;
using OrchardCore.Contents;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// Reads what a template shows of the site's content, so the templates of a design name no content type or field, and also
/// draw the types a site gets later.
/// </summary>
internal sealed partial class ContentCardReader
{
    // An order by date or list needs the items themselves, so a section looks at no more than this many of the newest.
    private const int MaxSorted = 200;

    // Enough of a type to tell which currency its prices are in.
    private const int MaxPriced = 50;

    private const int MaxSummaryLength = 180;

    private const int MaxFullLength = 600;

    private const int MaxWholeLength = 400;

    private const int MaxDetailLength = 60;

    private const int MaxDetails = 3;

    private static readonly string[] _imageExtensions = [".jpg", ".jpeg", ".png", ".gif", ".webp", ".avif", ".svg"];

    private static readonly string[] _addressSchemes = ["https:", "http:", "mailto:", "tel:"];

    private readonly IContentDefinitionManager _definitionManager;
    private readonly IContentManager _contentManager;
    private readonly ISession _session;
    private readonly ThemeWaitingListItems _waitingItems;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ISiteService _siteService;
    private readonly ILocalClock _localClock;
    private readonly AutorouteOptions _autorouteOptions;

    private readonly Dictionary<string, (ContentTypeDefinition Definition, ContentCardFields Fields)> _types = new(StringComparer.OrdinalIgnoreCase);

    public ContentCardReader(
        IContentDefinitionManager definitionManager,
        IContentManager contentManager,
        ISession session,
        ThemeWaitingListItems waitingItems,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        ISiteService siteService,
        ILocalClock localClock,
        IOptions<AutorouteOptions> autorouteOptions)
    {
        _definitionManager = definitionManager;
        _contentManager = contentManager;
        _session = session;
        _waitingItems = waitingItems;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _siteService = siteService;
        _localClock = localClock;
        _autorouteOptions = autorouteOptions.Value;
    }

    /// <summary>
    /// Reads an item.
    /// </summary>
    /// <param name="item">The item.</param>
    public async Task<ContentCard> ReadAsync(ContentItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var (definition, fields) = await GetTypeAsync(item.ContentType);
        var content = (JsonObject)item.Content;

        // Orchard Core shows the name of a field also when there is nothing in it.
        var shapes = fields.All.Where(field => IsEmpty((content[field.Part] as JsonObject)?[field.Name])).Select(field => field.Shape).ToList();
        var route = GetText(content, "AutoroutePart", "Path");
        var culture = CultureInfo.CurrentUICulture;

        // The top of the page shows a field in full, or leaves it where it is: nothing a page says may get lost.
        var introduction = ReadPlain(content, fields.Lead);
        var lead = Take(fields.Lead, field => ReadWhole(content, field));
        var (price, isNumber) = ReadPrice(content, fields.Price);
        Take(fields.Price, _ => price);
        var (date, hasTime) = await ReadDateAsync(content, fields.Date);
        Take(fields.Date, _ => date?.ToString("s", CultureInfo.InvariantCulture));
        var (imageField, image, imageText, isOnlyImage) = ReadImage(content, fields.All);
        Take(imageField, _ => isOnlyImage ? image : null);
        var link = Take(fields.Link, field => GetValue(content, field, "Url")?.ToString() is { } url && IsSafeAddress(url) ? url : null);

        // Only an article says when it was published: a price list or a page about the shop has no use for it.
        var hasBody = definition?.Parts.Any(part => part.PartDefinition.Name is "HtmlBodyPart" or "MarkdownBodyPart") == true;
        var list = await FindListAsync(content);
        var hasPage = !string.IsNullOrEmpty(route) && GetText(content, "AutoroutePart", "Disabled") != "true";
        var length = hasPage ? MaxSummaryLength : MaxFullLength;

        return new ContentCard
        {
            Item = item,
            Title = item.DisplayText,
            IsHome = await IsHomeAsync(item, content),
            IsPreview = await _waitingItems.AreShownAsync(),
            HasPage = hasPage,
            Lead = lead,
            Summary = Shorten(introduction) ?? Shorten(ReadPlain(content, fields.Description, isIntroduction: hasPage), length) ?? (hasBody ? Shorten(await ReadBodyAsync(item, hasPage), length) : null),
            Price = price,
            IsPriceNumber = isNumber,
            When = date?.ToString(hasTime ? "yyyy-MM-ddTHH:mm" : "yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateText = date?.ToString("D", culture),
            TimeText = hasTime ? date?.ToString("t", culture) : null,
            Day = date?.ToString("%d", culture),
            Month = date?.ToString("MMM", culture),
            Place = Take(fields.Place, field => ReadWhole(content, field)),
            Image = image,
            PageImage = isOnlyImage ? image : null,
            ImageText = imageText,
            LinkUrl = link,
            LinkText = link is null ? null : NullIfEmpty(GetValue(content, fields.Link, "Text")?.ToString()),
            PublishedText = hasBody && date is null && price is null && content["ContainedPart"] is not null && (item.PublishedUtc ?? item.CreatedUtc) is { } published
                ? (await _localClock.ConvertToLocalAsync(ToUtc(published))).ToString("D", culture)
                : null,

            // A date nobody can read as one is shown as it was written.
            Details = ReadDetails(content, date is null && fields.Date is { Type: "TextField" } ? [fields.Date, .. fields.Details] : fields.Details),
            List = list,
            Shapes = shapes,
        };

        string Take(ContentCardField field, Func<ContentCardField, string> read)
        {
            var value = field is null ? null : NullIfEmpty(read(field));

            if (value is not null)
            {
                shapes.Add(field.Shape);
            }

            return value;
        }
    }

    /// <summary>
    /// Reads the items of a type for a section of a page: published ones, and on a page a designer previews their drafts too.
    /// </summary>
    /// <param name="contentType">The type.</param>
    /// <param name="count">How many items.</param>
    /// <param name="show">Which ones.</param>
    public async Task<ContentCardGroup> ReadGroupAsync(string contentType, int count, ThemeStarterDesignSectionOrder show)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var (definition, fields) = await GetTypeAsync(contentType);

        if (user is null || definition is null)
        {
            return new ContentCardGroup();
        }

        var showsDrafts = await _waitingItems.AreShownAsync();
        var query = showsDrafts
            ? _session.Query<ContentItem, ContentItemIndex>(index => index.ContentType == contentType && index.Latest)
            : _session.Query<ContentItem, ContentItemIndex>(index => index.ContentType == contentType && index.Published);
        IEnumerable<ContentItem> items = await query
            .OrderByDescending(index => index.PublishedUtc)
            .ThenByDescending(index => index.Id)
            .Take(show == ThemeStarterDesignSectionOrder.Newest ? count : MaxSorted)
            .ListAsync(_contentManager);

        if (showsDrafts)
        {
            items = await _waitingItems.FilterAsync(items);
        }

        if (show == ThemeStarterDesignSectionOrder.ListOrder)
        {
            items = items.OrderBy(item => int.TryParse(GetText((JsonObject)item.Content, "ContainedPart", "Order"), out var order) ? order : int.MaxValue).ThenBy(item => item.Id);
        }

        if (show == ThemeStarterDesignSectionOrder.Upcoming)
        {
            // What happens today is still to come.
            var today = (await _localClock.GetLocalNowAsync()).Date;
            var dated = new List<(ContentItem Item, DateTime Date)>();
            var undated = new List<ContentItem>();

            foreach (var item in items)
            {
                if (await ReadDateAsync((JsonObject)item.Content, fields.Date) is not { Date: { } date })
                {
                    undated.Add(item);
                }
                else if (date >= today)
                {
                    dated.Add((item, date));
                }
            }

            // Nothing says that an item without a date is over, so it is shown after the ones that have one.
            items = dated.OrderBy(entry => entry.Date).Select(entry => entry.Item).Concat(undated);
        }

        var cards = new List<ContentCard>();

        foreach (var item in items)
        {
            if (item.Published && !await _authorizationService.AuthorizeAsync(user, CommonPermissions.ViewContent, item))
            {
                continue;
            }

            cards.Add(await ReadAsync(item));

            if (cards.Count == count)
            {
                break;
            }
        }

        var lists = cards.Select(card => card.List).DistinctBy(list => list?.ContentItemId).Take(2).ToArray();

        return new ContentCardGroup
        {
            Cards = cards,
            List = lists.Length == 1 ? lists[0] : null,
        };
    }

    /// <summary>
    /// Gets which items of a type a section shows best.
    /// </summary>
    /// <param name="contentType">The type.</param>
    public async Task<ThemeStarterDesignSectionOrder> GetOrderAsync(string contentType)
    {
        var (_, fields) = await GetTypeAsync(contentType);

        // A text such as "Mondays" puts nothing in order, so a list of prices stays one.
        var hasDates = fields.Date is not null && (fields.Date.Type != "TextField" || await ReadDatesAsync(contentType) is var dates && dates.Undated < dates.Items);

        return hasDates
            ? ThemeStarterDesignSectionOrder.Upcoming
            : fields.Price is not null ? ThemeStarterDesignSectionOrder.ListOrder : ThemeStarterDesignSectionOrder.Newest;
    }

    /// <summary>
    /// Reads what a section that shows what comes next finds, drafts included, to tell the person who makes it.
    /// </summary>
    /// <param name="contentType">The type.</param>
    public async Task<StarterDesignDates> ReadDatesAsync(string contentType, CancellationToken cancellationToken = default)
    {
        var (_, fields) = await GetTypeAsync(contentType);
        var items = (await _session
            .Query<ContentItem, ContentItemIndex>(index => index.ContentType == contentType && index.Latest)
            .OrderByDescending(index => index.PublishedUtc)
            .ThenByDescending(index => index.Id)
            .Take(MaxSorted)
            .ListAsync(_contentManager)).ToArray();
        var today = (await _localClock.GetLocalNowAsync()).Date;
        var over = 0;
        var undated = 0;

        foreach (var item in items)
        {
            if (await ReadDateAsync((JsonObject)item.Content, fields.Date) is not { Date: { } date })
            {
                undated++;
            }
            else if (date < today)
            {
                over++;
            }
        }

        return new StarterDesignDates(fields.Date?.Name, fields.Date?.Type == "TextField", items.Length, undated, over);
    }

    /// <summary>
    /// Lists prices of a type that are only a number, of items the user may see, drafts included.
    /// </summary>
    /// <param name="contentType">The type.</param>
    public async Task<IReadOnlyList<ThemeStarterDesignPrice>> ListPricesAsync(string contentType, CancellationToken cancellationToken = default)
    {
        var (_, fields) = await GetTypeAsync(contentType);

        if (fields.Price is null || _httpContextAccessor.HttpContext?.User is not { } user)
        {
            return [];
        }

        var items = await _session
            .Query<ContentItem, ContentItemIndex>(index => index.ContentType == contentType && index.Latest)
            .OrderByDescending(index => index.ModifiedUtc)
            .ThenByDescending(index => index.Id)
            .Take(MaxPriced)
            .ListAsync(_contentManager);
        var prices = new List<ThemeStarterDesignPrice>();

        foreach (var item in items)
        {
            if (ReadPrice((JsonObject)item.Content, fields.Price) is { IsNumber: true, Price: { } price } &&
                decimal.TryParse(price, NumberStyles.Number, CultureInfo.CurrentUICulture, out var amount) &&
                await _authorizationService.AuthorizeAsync(user, item.Published ? CommonPermissions.ViewContent : CommonPermissions.PreviewContent, item))
            {
                prices.Add(new ThemeStarterDesignPrice(item.DisplayText, amount));
            }
        }

        return prices;
    }

    private async Task<(ContentTypeDefinition Definition, ContentCardFields Fields)> GetTypeAsync(string contentType)
    {
        if (!_types.TryGetValue(contentType ?? string.Empty, out var type))
        {
            var definition = string.IsNullOrEmpty(contentType) ? null : await _definitionManager.GetTypeDefinitionAsync(contentType);

            _types[contentType ?? string.Empty] = type = (definition, ContentCardFields.Read(definition));
        }

        return type;
    }

    private async Task<bool> IsHomeAsync(ContentItem item, JsonObject content)
        => string.Equals(HomeRouteContent.GetContentItemId(await _siteService.GetSiteSettingsAsync(), _autorouteOptions), item.ContentItemId, StringComparison.OrdinalIgnoreCase) ||
            (!item.Published && GetText(content, "AutoroutePart", "SetHomepage") == "true");

    private async Task<ContentItem> FindListAsync(JsonObject content)
    {
        if (GetText(content, "ContainedPart", "ListContentItemId") is not { Length: > 0 } listId)
        {
            return null;
        }

        var version = await _waitingItems.AreShownAsync() ? VersionOptions.Latest : VersionOptions.Published;
        var list = await _contentManager.GetAsync(listId, version);

        return list is not null &&
            GetText((JsonObject)list.Content, "AutoroutePart", "Path") is { Length: > 0 } &&
            _httpContextAccessor.HttpContext?.User is { } user &&
            (list.Published ? await _authorizationService.AuthorizeAsync(user, CommonPermissions.ViewContent, list) : (await _waitingItems.FilterAsync([list])).Count > 0)
                ? list
                : null;
    }

    private async Task<string> ReadBodyAsync(ContentItem item, bool isIntroduction)
    {
        var body = (await _contentManager.PopulateAspectAsync<BodyAspect>(item))?.Body;

        if (body is null)
        {
            return null;
        }

        using var writer = new StringWriter();
        body.WriteTo(writer, System.Text.Encodings.Web.HtmlEncoder.Default);

        return ToPlain(writer.ToString(), isIntroduction);
    }

    private async Task<(DateTime? Date, bool HasTime)> ReadDateAsync(JsonObject content, ContentCardField field)
    {
        if (field?.Type == "TextField")
        {
            return ContentCardDate.Read(GetValue(content, field, "Text")?.ToString(), CultureInfo.CurrentUICulture) is { } written ? written : (null, false);
        }

        if (field is null || !DateTime.TryParse(GetValue(content, field, "Value")?.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date))
        {
            return (null, false);
        }

        // A date without a time is the same everywhere.
        return field.Type == "DateField"
            ? (date.Date, false)
            : ((await _localClock.ConvertToLocalAsync(ToUtc(date))).DateTime, true);
    }

    private static (string Price, bool IsNumber) ReadPrice(JsonObject content, ContentCardField field)
    {
        if (field is null)
        {
            return (null, false);
        }

        if (field.Type == "NumericField")
        {
            return decimal.TryParse(GetValue(content, field, "Value")?.ToString(), NumberStyles.Number | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var number)
                ? (number.ToString($"N{Math.Clamp(field.Scale, 0, 6)}", CultureInfo.CurrentUICulture), true)
                : (null, false);
        }

        var text = Shorten(ReadPlain(content, field));

        return (text, text is not null && decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentUICulture, out _));
    }

    // The first picture of the item, in whichever field it is. A media field can also hold a video or a document.
    private static (ContentCardField Field, string Path, string Text, bool IsOnly) ReadImage(JsonObject content, IReadOnlyList<ContentCardField> fields)
    {
        foreach (var field in fields.Where(field => field.Type == "MediaField"))
        {
            var paths = (GetValue(content, field, "Paths") as JsonArray)?.Select(path => path?.ToString()).ToArray() ?? [];
            var index = Array.FindIndex(paths, path => path is not null && _imageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase));

            if (index >= 0)
            {
                return (field, paths[index], (GetValue(content, field, "MediaTexts") as JsonArray)?.ElementAtOrDefault(index)?.ToString(), paths.Length == 1);
            }
        }

        return (null, null, null, false);
    }

    // A text that is short and has no links, lists or pictures says the same as plain text.
    private static string ReadWhole(JsonObject content, ContentCardField field)
    {
        var isPlain = field.Type switch
        {
            "HtmlField" => !MarkupPattern().IsMatch(GetValue(content, field, "Html")?.ToString() ?? string.Empty),
            "MarkdownField" => ReadPlain(content, field) == GetValue(content, field, "Markdown")?.ToString()?.Trim(),
            _ => true,
        };

        return isPlain && Shorten(ReadPlain(content, field), int.MaxValue) is { Length: <= MaxWholeLength } text ? text : null;
    }

    // The editor of a link checks its address. Content that came another way may not have been.
    private static bool IsSafeAddress(string address)
        => address.TrimStart() is var trimmed &&
            (trimmed.IndexOfAny([':', '/', '?', '#']) is var end && (end < 0 || trimmed[end] != ':') ||
                _addressSchemes.Any(scheme => trimmed.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)));

    private static List<ContentCardDetail> ReadDetails(JsonObject content, IReadOnlyList<ContentCardField> fields)
        => fields
            .Select(field => new ContentCardDetail
            {
                Label = field.Label,
                Text = field.Type switch
                {
                    "NumericField" => decimal.TryParse(GetValue(content, field, "Value")?.ToString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number.ToString($"N{Math.Clamp(field.Scale, 0, 6)}", CultureInfo.CurrentUICulture) : null,
                    "TimeField" => TimeSpan.TryParse(GetValue(content, field, "Value")?.ToString(), CultureInfo.InvariantCulture, out var time) ? DateTime.MinValue.Add(time).ToString("t", CultureInfo.CurrentUICulture) : null,
                    _ => ReadPlain(content, field),
                },
            })
            .Where(detail => detail.Text is { Length: > 0 and <= MaxDetailLength })
            .Take(MaxDetails)
            .ToList();

    private static string ReadPlain(JsonObject content, ContentCardField field, bool isIntroduction = false)
        => field?.Type switch
        {
            null => null,
            "HtmlField" => ToPlain(GetValue(content, field, "Html")?.ToString(), isIntroduction),
            "MarkdownField" => MarkdownPattern().Replace(GetValue(content, field, "Markdown")?.ToString() ?? string.Empty, "$1").Trim(),
            _ => GetValue(content, field, "Text")?.ToString()?.Trim(),
        };

    private static string ToPlain(string html, bool isIntroduction = false)
    {
        if (string.IsNullOrEmpty(html))
        {
            return null;
        }

        // What comes before the first heading introduces the rest, and a heading in the middle of a sentence makes no sense.
        if (isIntroduction && HeadingPattern().Match(html) is { Success: true } heading && !string.IsNullOrWhiteSpace(ToPlain(html[..heading.Index])))
        {
            html = html[..heading.Index];
        }

        // Two paragraphs are two words, also without a space between their tags.
        return BlockPattern().Replace(html, " $0").RemoveTags(htmlDecode: true).Trim();
    }

    private static bool IsEmpty(JsonNode node)
        => node switch
        {
            JsonObject values => values.All(value => IsEmpty(value.Value)),
            JsonArray items => items.All(IsEmpty),
            JsonValue value when value.TryGetValue<string>(out var text) => string.IsNullOrWhiteSpace(text),
            null => true,
            _ => false,
        };

    private static string Shorten(string text, int length = MaxSummaryLength)
    {
        text = NullIfEmpty(WhiteSpacePattern().Replace(text ?? string.Empty, " ").Trim());

        if (text is null || text.Length <= length)
        {
            return text;
        }

        var end = text.LastIndexOf(' ', length);

        return $"{text[..(end > 0 ? end : length)].TrimEnd(',', ';', ':', '.', ' ')}…";
    }

    private static JsonNode GetValue(JsonObject content, ContentCardField field, string name)
        => ((content[field.Part] as JsonObject)?[field.Name] as JsonObject)?[name];

    private static string GetText(JsonObject content, string part, string name)
        => (content[part] as JsonObject)?[name]?.ToString();

    private static DateTime ToUtc(DateTime date)
        => DateTime.SpecifyKind(date, DateTimeKind.Utc);

    private static string NullIfEmpty(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value;

    // Headings, emphasis, quotes and list marks go, and of a link its text stays.
    [GeneratedRegex(@"!?\[([^\]]*)\]\([^)]*\)|^[#>\s*+-]+|[*_`~]+", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex MarkdownPattern();

    [GeneratedRegex(@"<(?:/p|/div|/li|/h[1-6]|br)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BlockPattern();

    [GeneratedRegex(@"<(?!/?(?:p|br|span|div)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MarkupPattern();

    [GeneratedRegex(@"<h[1-6]\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpacePattern();
}
