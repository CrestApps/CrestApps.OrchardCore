using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Core.Validation;
using CrestApps.OrchardCore.Theming.Core.Schemes;
using CrestApps.OrchardCore.Theming.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Theming.Controllers;

/// <summary>
/// The color schemes of the site's theme: the list, the editor with its live preview, and the choice of the default.
/// </summary>
[Admin]
public sealed class SchemesController : CatalogAdminController<ThemeScheme>
{
    /// <summary>
    /// The id the scheme being edited has in the editor's preview.
    /// </summary>
    public const string PreviewSchemeId = "preview";

    private readonly IDisplayManager<ThemeScheme> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="SchemesController"/> class.
    /// </summary>
    /// <param name="manager">The manager of the schemes.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="displayManager">The display manager.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SchemesController(
        INamedCatalogManager<ThemeScheme> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<ThemeScheme> displayManager,
        INotifier notifier,
        IHtmlLocalizer<SchemesController> htmlLocalizer,
        IStringLocalizer<SchemesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => ThemingPermissions.ManageSiteTheme;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Color scheme"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New color scheme"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The color scheme has been added."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The color scheme has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The color scheme has been deleted."];

    /// <summary>
    /// Lists the schemes.
    /// </summary>
    /// <param name="options">The search.</param>
    /// <param name="pagerParameters">The page.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The list.</returns>
    [Admin("theming/schemes", "ThemeSchemesIndex")]
    public Task<IActionResult> Index(
        CatalogEntryOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        options.BulkActions =
        [
            new SelectListItem(S["Delete"], nameof(CatalogEntryAction.Remove)),
        ];

        return IndexAsync(options, pagerParameters, pagerOptions, shapeFactory);
    }

    /// <summary>
    /// Searches the schemes.
    /// </summary>
    /// <param name="model">The submitted list.</param>
    /// <param name="pagerParameters">The page.</param>
    /// <returns>A redirect to the filtered list.</returns>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("theming/schemes", "ThemeSchemesIndex")]
    public Task<IActionResult> IndexFilterPost(ListCatalogEntryViewModel model, PagerParameters pagerParameters)
        => IndexFilterPostAsync(model, pagerParameters);

    /// <summary>
    /// Deletes the checked schemes, except the default one.
    /// </summary>
    /// <param name="options">The chosen action.</param>
    /// <param name="itemIds">The ids of the checked schemes.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.BulkAction")]
    [Admin("theming/schemes", "ThemeSchemesIndex")]
    public async Task<IActionResult> IndexPost(CatalogEntryOptions options, IEnumerable<string> itemIds)
        => options?.BulkAction == CatalogEntryAction.Remove
            ? await BulkDeleteAsync(itemIds)
            : RedirectToAction(nameof(Index));

    /// <summary>
    /// Shows the form of a new scheme.
    /// </summary>
    /// <returns>The form.</returns>
    [Admin("theming/schemes/create", "ThemeSchemesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    /// <summary>
    /// Adds a scheme.
    /// </summary>
    /// <returns>A redirect to the list, or the form when it is not valid.</returns>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("theming/schemes/create", "ThemeSchemesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    /// <summary>
    /// Shows the form of a scheme.
    /// </summary>
    /// <param name="id">The id of the scheme.</param>
    /// <returns>The form.</returns>
    [Admin("theming/schemes/edit/{id}", "ThemeSchemesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>
    /// Changes a scheme.
    /// </summary>
    /// <param name="id">The id of the scheme.</param>
    /// <returns>A redirect to the list, or the form when it is not valid.</returns>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("theming/schemes/edit/{id}", "ThemeSchemesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>
    /// Deletes a scheme.
    /// </summary>
    /// <param name="id">The id of the scheme.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [Admin("theming/schemes/delete/{id}", "ThemeSchemesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);

    /// <summary>
    /// Makes a scheme the one pages use until a visitor picks another.
    /// </summary>
    /// <param name="id">The id of the scheme.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [Admin("theming/schemes/default/{id}", "ThemeSchemesMakeDefault")]
    public async Task<IActionResult> MakeDefault(string id)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (string.IsNullOrEmpty(id) || await Manager.FindByIdAsync(id) is not { } scheme)
        {
            return NotFound();
        }

        if (!scheme.IsDefault)
        {
            scheme.IsDefault = true;
            await Manager.UpdateAsync(scheme);
        }

        await Notifier.SuccessAsync(H["{0} is now the default color scheme.", scheme.Name]);

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Writes the stylesheet of the scheme being edited, without saving it, for the editor's preview.
    /// </summary>
    /// <returns>The CSS, or no content while the scheme has a value that saving would refuse, such as a color that is still being typed.</returns>
    [HttpPost]
    [Admin("theming/schemes/preview", "ThemeSchemesPreview")]
    public async Task<IActionResult> Preview()
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        var scheme = new ThemeScheme();

        await _displayManager.UpdateEditorAsync(scheme, _updateModelAccessor.ModelUpdater, isNew: true);
        await CatalogEntryValidation.ValidateAsync(Manager, scheme, _updateModelAccessor.ModelUpdater, ValidationPrefix);

        // The name is not drawn, so a scheme that has none yet, or one another scheme has, is previewed all the same.
        if (ModelState.Any(entry => entry.Value.Errors.Count > 0 && entry.Key.Split('.')[^1] != nameof(ThemeScheme.Name)))
        {
            return NoContent();
        }

        scheme.ItemId = PreviewSchemeId;

        var css = ThemeSchemeStylesheet.Build([scheme]);

        return css.Length > 0 ? Content(css, "text/css; charset=utf-8") : NoContent();
    }

    /// <inheritdoc/>
    protected override async Task<bool> InitializeNewAsync(ThemeScheme model)
    {
        var schemes = await Manager.GetAllAsync();

        model.Position = schemes.Select(scheme => scheme.Position).DefaultIfEmpty(-1).Max() + 1;
        model.Primary = "#0d6efd";
        model.Deep = "#212529";
        model.Ink = "#212529";
        model.Accent = "#6ea8fe";

        return true;
    }

    /// <inheritdoc/>
    protected override async Task<bool> CanDeleteAsync(ThemeScheme model)
    {
        if (!model.IsDefault)
        {
            return true;
        }

        await Notifier.WarningAsync(H["{0} is the default color scheme, so it was kept. Make another scheme the default to delete it.", model.Name]);

        return false;
    }
}
