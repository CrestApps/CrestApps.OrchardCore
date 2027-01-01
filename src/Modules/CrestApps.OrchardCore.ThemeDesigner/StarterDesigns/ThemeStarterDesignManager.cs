using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Extensions;
using OrchardCore.Environment.Extensions;

namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// Makes the items of a profile from a starter design, and knows which of them someone changed since.
/// </summary>
internal sealed class ThemeStarterDesignManager : IThemeStarterDesignManager
{
    private readonly IEnumerable<IThemeStarterDesignProvider> _providers;
    // None while the site has no content.
    private readonly IStarterDesignSectionSource _sectionSource;
    // None while the site has no media library.
    private readonly IStarterDesignPictures _pictures;
    private readonly IThemeProfileManager _profileManager;
    private readonly IThemeShapeExplorer _shapeExplorer;
    private readonly IExtensionManager _extensionManager;
    private readonly ThemeSiteItems _siteItems;
    private readonly ThemeDesignAccess _access;
    private readonly ThemeProfileStore _store;
    private readonly ThemeProfileEditor _editor;

    internal readonly IStringLocalizer S;

    public ThemeStarterDesignManager(
        IEnumerable<IThemeStarterDesignProvider> providers,
        IEnumerable<IStarterDesignSectionSource> sectionSources,
        IEnumerable<IStarterDesignPictures> pictures,
        IThemeProfileManager profileManager,
        IThemeShapeExplorer shapeExplorer,
        IExtensionManager extensionManager,
        ThemeSiteItems siteItems,
        ThemeDesignAccess access,
        ThemeProfileStore store,
        ThemeProfileEditor editor,
        IStringLocalizer<ThemeStarterDesignManager> stringLocalizer)
    {
        _providers = providers;
        _sectionSource = sectionSources.FirstOrDefault();
        _pictures = pictures.FirstOrDefault();
        _profileManager = profileManager;
        _shapeExplorer = shapeExplorer;
        _extensionManager = extensionManager;
        _siteItems = siteItems;
        _access = access;
        _store = store;
        _editor = editor;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ThemeStarterDesign>> GetDesignsAsync(CancellationToken cancellationToken = default)
    {
        var designs = new List<ThemeStarterDesign>();

        foreach (var provider in _providers)
        {
            designs.AddRange(await provider.GetDesignsAsync(cancellationToken));
        }

        return designs
            .DistinctBy(design => design.Name, StringComparer.OrdinalIgnoreCase)
            .OrderBy(design => design.Order)
            .ThenBy(design => design.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    /// <inheritdoc />
    public async Task<bool> CanApplyAsync(CancellationToken cancellationToken = default)
        => (await GetRefusalsAsync()).Count == 0;

    /// <inheritdoc />
    public async Task<bool> CanChoosePicturesAsync(CancellationToken cancellationToken = default)
        => _pictures is not null && await _pictures.CanChooseAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<ThemeStarterDesign> FindAsync(string name, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(name)
            ? null
            : (await GetDesignsAsync(cancellationToken)).FirstOrDefault(design => string.Equals(design.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> ListFonts()
        => StarterDesignFonts.Descriptions;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, string>> ListSectionTypesAsync(CancellationToken cancellationToken = default)
        => _sectionSource is null ? new Dictionary<string, string>() : await _sectionSource.ListTypesAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ThemeStarterDesignPrice>> ListPricesAsync(CancellationToken cancellationToken = default)
        => _sectionSource is null ? [] : await _sectionSource.ListPricesAsync(cancellationToken) ?? [];

    /// <inheritdoc />
    public async Task<ThemeStarterDesignPlan> PlanAsync(ThemeStarterDesignRequest request, CancellationToken cancellationToken = default)
        => (await WorkOutAsync(request, cancellationToken)).Plan;

    /// <inheritdoc />
    public async Task<(ThemeDesignResult Result, ThemeStarterDesignPlan Plan)> ApplyAsync(ThemeStarterDesignRequest request, CancellationToken cancellationToken = default)
    {
        var work = await WorkOutAsync(request, cancellationToken);

        if (work.Plan.Errors.Count > 0)
        {
            return (ThemeDesignResult.Failed(work.Plan.Errors), work.Plan);
        }

        var isNew = string.IsNullOrEmpty(request.ProfileId);
        var profileId = request.ProfileId;

        if (isNew)
        {
            var created = await _profileManager.CreateAsync(request.NewProfileName, request.NewProfileDescription, cancellationToken);

            if (!created.Succeeded)
            {
                return (created, work.Plan);
            }

            profileId = created.Id;
        }

        var profile = await _store.FindAsync(profileId, cancellationToken);
        var result = await _editor.ApplyAsync(profile, work.Changed, work.Removed, ThemeProfileItemVersionSource.StarterDesign);

        if (!result.Succeeded)
        {
            if (isNew)
            {
                await _profileManager.DeleteAsync(profileId, cancellationToken);
            }

            return (result, work.Plan);
        }

        var content = new ThemeProfileContent(profile.Items);

        // What is kept as someone changed it stays theirs, so the hash of the design's own version is remembered for it.
        profile.StarterDesign = new ThemeProfileStarterDesign
        {
            Name = work.Plan.Design.Name,
            Settings = work.Plan.Settings,
            Items = work.Items.ToDictionary(
                item => ThemeProfileContent.GetKey(item.Kind, item.Name),
                item => (work.Changed.Contains(item) ? content.Find(item.Kind, item.Name) : item).GetFingerprint(),
                StringComparer.OrdinalIgnoreCase),
        };

        await _store.SaveAsync(profile, cancellationToken);

        return (ThemeDesignResult.Success(profileId).WithWarnings(work.Plan.Notes), work.Plan);
    }

    private async Task<Work> WorkOutAsync(ThemeStarterDesignRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var plan = new ThemeStarterDesignPlan { Design = await FindAsync(request.DesignName, cancellationToken) };
        var work = new Work(plan);

        if (await GetRefusalsAsync() is { Count: > 0 } refusals)
        {
            plan.Errors = refusals;

            return work;
        }

        if (plan.Design is not { } design)
        {
            plan.Errors = [S["There is no starter design named '{0}'. These are: {1}.", request.DesignName, string.Join(", ", (await GetDesignsAsync(cancellationToken)).Select(design => design.Name))]];

            return work;
        }

        if (!string.IsNullOrEmpty(request.ProfileId))
        {
            plan.Profile = await _profileManager.GetAsync(request.ProfileId, cancellationToken);

            if (plan.Profile is null)
            {
                plan.Errors = [S["There is no such profile. Someone may have deleted it."]];

                return work;
            }
        }

        var applied = plan.Profile?.StarterDesign;
        var notes = new List<string>();
        var kept = await ChooseSiteTemplatesAsync(plan, applied, request.KeepSiteTemplates);

        var values = StarterDesignValues.Create(design, Merge(design, applied, request.Settings), await GetSectionsAsync(design, applied, request.Settings, notes), await ListSectionTypesAsync(cancellationToken), S, request.NamesParameters);

        plan.Settings = values.Settings;
        notes.InsertRange(0, values.Notes);

        // All of it is checked at once, so one answer names everything that is wrong.
        var valueErrors = values.Errors.Concat(await CheckPicturesAsync(design, applied, request.Settings, values, notes, cancellationToken)).ToArray();
        var errors = valueErrors.Select(error => error.Message).ToList();

        plan.ValueErrors = valueErrors;

        if (plan.Profile is null && await _profileManager.CheckNameAsync(request.NewProfileName, cancellationToken: cancellationToken) is { } nameError)
        {
            errors.Insert(0, nameError);
        }

        if (errors.Count > 0)
        {
            plan.Errors = errors;
            AddSiteTemplatesQuestion(plan, applied);

            return work;
        }

        work.Items.AddRange(await CreateItemsAsync(design, values, kept));

        Compare(work, applied, request.ReplaceExisting, notes);
        AddSiteTemplateNotes(work, applied, kept, notes);

        if (StarterDesignFooter.LeavesOutWidgets(values.Settings) && _sectionSource is not null && await _sectionSource.CountWidgetsAsync(StarterDesignFooter.Zone, cancellationToken) is > 0 and var count)
        {
            notes.Add(S.Plural(count, "The site has 1 widget in its Footer zone. The design has a footer of its own and doesn't show it.", "The site has {0} widgets in its Footer zone. The design has a footer of its own and doesn't show them."));
            notes.Add(request.NamesParameters
                ? S["To show what is in the Footer zone too, set {0} to true.", StarterDesignFooter.WidgetsParameter]
                : S["To show what is in the Footer zone too, open 'Change design' and turn on 'Show the widgets in the Footer zone'."]);
        }

        plan.Notes = notes;

        return work;
    }

    private Task<IReadOnlyList<string>> GetRefusalsAsync()
        => _access.GetRefusalsAsync([ThemeProfileItemKinds.SiteTemplate, ThemeProfileItemKinds.Stylesheet]);

    // What was given now, over what the profile had. Another design has its own colors and fonts, and says the same things.
    private static Dictionary<string, string> Merge(ThemeStarterDesign design, ThemeProfileStarterDesign applied, ThemeStarterDesignSettings settings)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var isSame = IsSame(design, applied);

        foreach (var (name, value) in applied?.Settings?.Values ?? [])
        {
            if (design.Parameters.Find(parameter => string.Equals(parameter.Name, name, StringComparison.OrdinalIgnoreCase)) is { } parameter &&
                (isSame || parameter.Type is not (ThemeStarterDesignParameterType.Color or ThemeStarterDesignParameterType.Font)))
            {
                values[name] = value;
            }
        }

        foreach (var (name, value) in settings?.Values ?? [])
        {
            values[name] = value;
        }

        return values;
    }

    private async Task<IReadOnlyList<ThemeStarterDesignSection>> GetSectionsAsync(ThemeStarterDesign design, ThemeProfileStarterDesign applied, ThemeStarterDesignSettings settings, List<string> notes)
    {
        var sections = settings?.Sections ?? applied?.Settings?.Sections?.Take(design.MaxSections).ToList();

        if (sections is null)
        {
            sections = _sectionSource is null ? [] : await _sectionSource.ChooseAsync(design.MaxSections);
            notes.Add(sections.Count == 0
                ? S["The home page gets no sections, because the site has no list with a page and items yet."]
                : S["The home page gets a section for each of these: {0}.", string.Join(", ", sections.Select(section => section.ContentType))]);
        }

        // A type the profile had a section for may be gone since. Only a section that is asked for now is an error.
        if (settings?.Sections is null && applied is not null)
        {
            var types = await ListSectionTypesAsync();
            var gone = sections.Where(section => !types.ContainsKey(section.ContentType)).ToArray();

            if (gone.Length > 0)
            {
                sections = sections.Except(gone).ToList();
                notes.Add(S["The home page no longer has a section for these, which the site can't show any more: {0}.", string.Join(", ", gone.Select(section => section.ContentType))]);
            }
        }

        if (_sectionSource is not null)
        {
            sections = await ShowWhatListsHoldAsync(sections, design.MaxSections, notes);
        }

        foreach (var section in _sectionSource is null ? [] : sections)
        {
            section.Show ??= await _sectionSource.GetOrderAsync(section.ContentType);

            if (section.Show == ThemeStarterDesignSectionOrder.Upcoming)
            {
                AddDateNotes(section.ContentType, await _sectionSource.ReadDatesAsync(section.ContentType), notes);
            }
        }

        return sections;
    }

    // The page of a list is one item, so a section of it would show one link and none of the drinks or events people mean.
    private async Task<List<ThemeStarterDesignSection>> ShowWhatListsHoldAsync(List<ThemeStarterDesignSection> sections, int max, List<string> notes)
    {
        var result = new List<ThemeStarterDesignSection>();
        var room = Math.Max(0, max - sections.Count);

        foreach (var section in sections)
        {
            var held = await _sectionSource.ListHeldTypesAsync(section.ContentType) ?? [];

            if (held.Count == 0)
            {
                result.Add(section);

                continue;
            }

            var added = held
                .Where(type => !sections.Concat(result).Any(other => string.Equals(other.ContentType?.Trim(), type, StringComparison.OrdinalIgnoreCase)))
                .Take(room + 1)
                .ToArray();

            room -= Math.Max(0, added.Length - 1);
            result.AddRange(added.Select((type, index) => new ThemeStarterDesignSection
            {
                ContentType = type,
                Heading = index == 0 ? section.Heading : null,
                Text = index == 0 ? section.Text : null,
                Show = section.Show,

                // One is how many pages the list has.
                Count = section.Count == 1 ? ThemeStarterDesignSection.DefaultCount : section.Count,
            }));
            notes.Add(S["'{0}' is the page of a list, so the home page shows what the list holds: {1}.", section.ContentType, string.Join(", ", held)]);
        }

        return result;
    }

    // A section that shows what comes next needs dates. What it does without them is said, so it can be put right.
    private void AddDateNotes(string contentType, StarterDesignDates dates, List<string> notes)
    {
        if (dates.Items == 0)
        {
            return;
        }

        if (dates.Field is null)
        {
            notes.Add(S["'{0}' has no field for a date, so nobody knows which item comes next. Its section shows the newest ones. A Date Time field puts them in order.", contentType]);
        }
        else if (dates.Undated > 0 && dates.IsText)
        {
            notes.Add(S["The date of '{0}' is in the text field {1}, and it can't be read in {2} of {3} items. Those come last and show the text as it is. A date written such as January 15, 2027, 6 PM can be read; a Date Time field always can.", contentType, dates.Field, dates.Undated, dates.Items]);
        }
        else if (dates.Undated > 0)
        {
            notes.Add(S["{0} of the {1} items of '{2}' have no date in {3}. Those come last.", dates.Undated, dates.Items, contentType, dates.Field]);
        }

        if (dates.Over == dates.Items)
        {
            notes.Add(S["Every item of '{0}' is over, so its section isn't on the home page until there is a new one.", contentType]);
        }
    }

    // The site's own template for one content type may show more than the content: the sections of a home page, or a form. The
    // design's general one wouldn't, so it takes its place only when someone says so. Returns the ones that are kept.
    private async Task<string[]> ChooseSiteTemplatesAsync(ThemeStarterDesignPlan plan, ThemeProfileStarterDesign applied, bool? keep)
    {
        var design = plan.Design;
        var profile = new ThemeProfileContent(plan.Profile?.Items);
        var made = (applied?.Items?.Keys ?? Enumerable.Empty<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var own = (await _siteItems.GetAsync()).OfKind(ThemeProfileItemKinds.SiteTemplate).Select(item => item.Name).ToArray();

        // One the profile has of its own is in the design's way, which is another question.
        plan.ReplacedSiteTemplates = own.Where(design.Templates.ContainsKey).ToArray();
        plan.SiteTemplates = own
            .Where(name => !design.Templates.ContainsKey(name) && design.Templates.Keys.Any(general => IsMoreSpecific(name, general)))
            .Where(name => IsMade(name) || profile.Find(ThemeProfileItemKinds.SiteTemplate, name) is null)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (plan.SiteTemplates.Count == 0)
        {
            return [];
        }

        var replaced = plan.SiteTemplates.Count(IsMade);

        plan.KeepsSiteTemplates = keep ?? (applied is null ? null : replaced == 0 ? true : replaced == plan.SiteTemplates.Count ? false : null);

        return keep is null
            ? plan.SiteTemplates.Where(name => !IsMade(name)).ToArray()
            : keep.Value ? [.. plan.SiteTemplates] : [];

        bool IsMade(string name)
            => made.Contains(ThemeProfileContent.GetKey(ThemeProfileItemKinds.SiteTemplate, name));
    }

    // Nothing is applied before someone says what happens to the site's own templates.
    private bool AddSiteTemplatesQuestion(ThemeStarterDesignPlan plan, ThemeProfileStarterDesign applied)
    {
        if (applied is not null || plan.KeepsSiteTemplates is not null || plan.SiteTemplates.Count == 0)
        {
            return false;
        }

        plan.Errors = [.. plan.Errors, S["The site has templates of its own that the design would take the place of: {0}. What they show besides the content, such as the sections of a home page or a form, would then be gone from those pages. Say whether the design replaces them or they are kept.", string.Join(", ", plan.SiteTemplates)]];

        return true;
    }

    private void AddSiteTemplateNotes(Work work, ThemeProfileStarterDesign applied, string[] kept, List<string> notes)
    {
        var plan = work.Plan;

        if (AddSiteTemplatesQuestion(plan, applied))
        {
            return;
        }

        // The design's own one that someone changed stays in the profile, in front of the site's, until it may be replaced.
        var shown = kept
            .Where(name => plan.Profile?.Items.Find(item => item.Kind == ThemeProfileItemKinds.SiteTemplate && string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)) is not { } item || work.Removed.Contains(item.ItemId))
            .ToArray();

        if (shown.Length > 0)
        {
            notes.Add(S["These templates of the site are kept, and show as they are in the layout of the design: {0}.", string.Join(", ", shown)]);
        }

        var replaced = plan.ReplacedSiteTemplates
            .Concat(plan.SiteTemplates.Except(kept))
            .Where(name => applied?.Items?.ContainsKey(ThemeProfileContent.GetKey(ThemeProfileItemKinds.SiteTemplate, name)) != true)
            .ToArray();

        if (replaced.Length > 0)
        {
            notes.Add(S["The design takes the place of these templates of the site: {0}. The site keeps them, and shows them again without this profile.", string.Join(", ", replaced)]);
        }
    }

    // A picture that isn't there shows as a broken one. One the design had already may be gone since, which someone who changes
    // a color can't help.
    private async Task<IReadOnlyList<ThemeStarterDesignError>> CheckPicturesAsync(ThemeStarterDesign design, ThemeProfileStarterDesign applied, ThemeStarterDesignSettings given, StarterDesignValues values, List<string> notes, CancellationToken cancellationToken)
    {
        var errors = new List<ThemeStarterDesignError>();

        foreach (var parameter in _pictures is null ? [] : design.Parameters.Where(parameter => parameter.Type == ThemeStarterDesignParameterType.Image))
        {
            if (values.Settings.Values.GetValueOrDefault(parameter.Name) is not { Length: > 0 } path ||
                values.Errors.Any(error => error.Parameter == parameter.Name) ||
                await _pictures.ExistsAsync(path, cancellationToken))
            {
                continue;
            }

            var isNew = given?.Values?.Keys.Any(name => string.Equals(name, parameter.Name, StringComparison.OrdinalIgnoreCase)) == true &&
                applied?.Settings?.Values?.GetValueOrDefault(parameter.Name) != path;
            var message = S["{0}: there is no picture '{1}' in the media library.", values.GetLabel(parameter), path];

            if (isNew)
            {
                errors.Add(new ThemeStarterDesignError { Message = message, Parameter = parameter.Name });
            }
            else
            {
                notes.Add(message);
            }
        }

        return errors;
    }

    private async Task<IReadOnlyList<ThemeProfileItem>> CreateItemsAsync(ThemeStarterDesign design, StarterDesignValues values, IReadOnlyCollection<string> kept)
    {
        var items = new List<ThemeProfileItem>();
        var description = S["Made by the starter design '{0}'", design.DisplayName].Value;
        var specific = await ListSpecificTemplatesAsync();

        foreach (var (name, source) in design.Templates)
        {
            var content = values.Render(source, isStylesheet: false);

            // A theme's template for one content type or menu wins over a general one, and would draw it without its styles.
            items.AddRange(specific
                .Where(other => IsMoreSpecific(other, name) && !design.Templates.ContainsKey(other) && !kept.Contains(other, StringComparer.OrdinalIgnoreCase))
                .Prepend(name)
                .Select(name => new ThemeProfileItem
                {
                    Kind = ThemeProfileItemKinds.SiteTemplate,
                    Name = name,
                    Description = description,
                    Content = content,
                }));
        }

        foreach (var (name, source) in design.Stylesheets)
        {
            items.Add(new ThemeProfileItem
            {
                Kind = ThemeProfileItemKinds.Stylesheet,
                Name = name,
                Description = description,
                Resource = new SiteResource
                {
                    Name = name,
                    Description = description,
                    Type = SiteResourceType.Stylesheet,
                    Placement = SiteResourcePlacement.Global,
                    Target = SiteResourceTarget.Frontend,
                    Content = values.Render(source, isStylesheet: true),
                },
            });
        }

        return items;
    }

    // The ones of the theme, and the ones the site has of its own. A module's template shows what only the module knows.
    private async Task<string[]> ListSpecificTemplatesAsync()
        => (await _shapeExplorer.ListShapesAsync(ThemeDesignScope.Site, null, 0, int.MaxValue)).Shapes
            .Where(shape => IsFromTheme(shape.BindingSource))
            .Select(shape => shape.ShapeType)
            .Concat((await _siteItems.GetAsync()).OfKind(ThemeProfileItemKinds.SiteTemplate).Select(item => item.Name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private bool IsFromTheme(string bindingSource)
        => bindingSource?.Split('/') is ["Areas", var id, ..] && _extensionManager.GetExtension(id) is { Exists: true } extension && extension.Manifest.IsTheme();

    /// <summary>
    /// Gets whether a template draws some of what a general one draws: <c>Content__Blog</c> of what <c>Content</c> draws, and
    /// <c>Blog__ListPart</c> of what <c>ListPart</c> does.
    /// </summary>
    /// <param name="other">The name of the template.</param>
    /// <param name="name">The name of the general one.</param>
    internal static bool IsMoreSpecific(string other, string name)
        => name is "Content" or "Content_Summary" or "Menu" or "MenuItem"
            ? other.StartsWith($"{name}__", StringComparison.OrdinalIgnoreCase)
            : name is "ListPart" && other.EndsWith($"__{name}", StringComparison.OrdinalIgnoreCase);

    private void Compare(Work work, ThemeProfileStarterDesign applied, bool? replaceExisting, List<string> notes)
    {
        var plan = work.Plan;
        var before = new ThemeProfileContent(plan.Profile?.Items);
        var made = new Dictionary<string, string>(applied?.Items ?? [], StringComparer.OrdinalIgnoreCase);
        var inTheWay = new List<string>();
        var restored = new List<string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in work.Items)
        {
            names.Add(ThemeProfileContent.GetKey(item.Kind, item.Name));

            var existing = before.Find(item.Kind, item.Name);

            item.ItemId = existing?.ItemId;

            if (existing is null || IsUntouched(existing) || existing.GetFingerprint() == item.GetFingerprint())
            {
                work.Changed.Add(item);

                continue;
            }

            inTheWay.Add(existing.Name);

            // The values of the design are in its stylesheet, and its templates are nothing without it. So applying the design
            // again brings it back, unless someone says to keep the other one.
            var isLost = replaceExisting is null &&
                item.Kind == ThemeProfileItemKinds.Stylesheet &&
                IsSame(plan.Design, applied) &&
                !ThemeStarterDesignParts.IsStylesheetKept(item, existing);

            if (isLost)
            {
                restored.Add(existing.Name);
            }

            if (replaceExisting == true || isLost)
            {
                work.Changed.Add(item);
            }
        }

        // What an earlier design made and this one has no use for.
        foreach (var item in before.Items.Where(item => made.ContainsKey(ThemeProfileContent.GetKey(item.Kind, item.Name)) && !names.Contains(ThemeProfileContent.GetKey(item.Kind, item.Name))))
        {
            if (!IsUntouched(item))
            {
                inTheWay.Add(item.Name);
            }

            if (IsUntouched(item) || replaceExisting == true)
            {
                work.Removed.Add(item.ItemId);
            }
        }

        plan.InTheWay = inTheWay;
        plan.Changes = ThemeProfileComparer.Compare(
            before,
            new ThemeProfileContent(before.Items
                .Where(item => !work.Removed.Contains(item.ItemId) && !work.Changed.Exists(changed => changed.ItemId == item.ItemId))
                .Concat(work.Changed)));

        if (restored.Count > 0)
        {
            notes.Add(S["This no longer had the rules of the design, and is as the design makes it again: {0}. The other version is in its history.", string.Join(", ", restored)]);
        }

        if (inTheWay.Count > restored.Count && replaceExisting != true)
        {
            var list = string.Join(", ", inTheWay.Except(restored));

            if (replaceExisting is null && !IsSame(plan.Design, applied))
            {
                plan.Errors = [S["The profile '{0}' has these already, and the design didn't make them or someone changed them since: {1}. Say whether they are replaced or kept, or add a profile for the design. What is replaced stays in the history of each item.", plan.Profile.Name, list]];
            }
            else
            {
                notes.Add(S["These were changed since the design made them, and stay as they are: {0}. The new values are not in them.", list]);
            }
        }

        var others = before.Items
            .Where(item => !item.Hidden && item.Kind is ThemeProfileItemKinds.SiteTemplate or ThemeProfileItemKinds.Stylesheet)
            .Where(item => !work.Removed.Contains(item.ItemId) && !names.Contains(ThemeProfileContent.GetKey(item.Kind, item.Name)))
            .Select(item => item.Name)
            .ToArray();

        if (others.Length > 0 && !IsSame(plan.Design, applied))
        {
            notes.Add(S["The profile keeps these too, and they can change how the design looks: {0}.", string.Join(", ", others)]);
        }

        bool IsUntouched(ThemeProfileItem item)
            => made.TryGetValue(ThemeProfileContent.GetKey(item.Kind, item.Name), out var hash) && hash == item.GetFingerprint();
    }

    private static bool IsSame(ThemeStarterDesign design, ThemeProfileStarterDesign applied)
        => string.Equals(design.Name, applied?.Name, StringComparison.OrdinalIgnoreCase);

    private sealed record Work(ThemeStarterDesignPlan Plan)
    {
        public List<ThemeProfileItem> Items { get; } = [];

        public List<ThemeProfileItem> Changed { get; } = [];

        public List<string> Removed { get; } = [];
    }
}
