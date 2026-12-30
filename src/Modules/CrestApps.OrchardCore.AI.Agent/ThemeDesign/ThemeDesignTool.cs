using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Extensions;
using OrchardCore.Environment.Extensions;
using OrchardCore.Security.Permissions;
using LiquidPermissions = OrchardCore.Liquid.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// The base of the theme design tools: they read the active themes and change the appearance profile the signed-in user
/// works on, which visitors don't see until it is published.
/// </summary>
public abstract class ThemeDesignTool : AIFunction
{
    /// <summary>
    /// The options the tools write their results with.
    /// </summary>
    protected static readonly JsonSerializerOptions ResultOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,

        // A model reads this, and never a browser: escaping each < of a page's markup makes it several times longer.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc />
    protected sealed override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var logger = arguments.Services.GetRequiredService<ILoggerFactory>().CreateLogger(GetType());

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", Name);
        }

        var result = await InvokeAsync(arguments, arguments.Services, cancellationToken);

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", Name);
        }

        return result;
    }

    /// <summary>
    /// Runs the tool.
    /// </summary>
    /// <param name="arguments">The arguments the model gave.</param>
    /// <param name="services">The request's services.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    protected abstract ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the <c>scope</c> argument: <c>admin</c> for the admin, anything else for the front end.
    /// </summary>
    /// <param name="arguments">The arguments the model gave.</param>
    /// <returns>The side of the site the call names.</returns>
    internal static ThemeDesignScope GetScope(AIFunctionArguments arguments)
        => arguments.TryGetFirstString("scope", out var scope) && string.Equals(scope, "admin", StringComparison.OrdinalIgnoreCase)
            ? ThemeDesignScope.Admin
            : ThemeDesignScope.Site;

    /// <summary>
    /// Writes <paramref name="value"/> as JSON for the model.
    /// </summary>
    /// <param name="value">The value to write.</param>
    protected static string Serialize(object value)
        => JsonSerializer.Serialize(value, ResultOptions);

    /// <summary>
    /// Writes the outcome of a change to a profile for the model.
    /// </summary>
    /// <param name="result">The outcome.</param>
    /// <param name="success">What to say when the change was made.</param>
    protected static string Report(ThemeDesignResult result, string success)
        => result.Succeeded
            ? string.Join(" ", result.Warnings.Prepend(success))
            : "The change was not made: " + string.Join(" ", result.Errors);

    /// <summary>
    /// Gets whether the caller of the tool has <paramref name="permission"/>.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="permission">The permission.</param>
    protected static async Task<bool> CanAsync(IServiceProvider services, Permission permission)
    {
        var user = AIToolCallerPrincipal.Get(services);

        return user is not null && await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, permission);
    }

    /// <summary>
    /// Gets the permission a side of the site's templates need.
    /// </summary>
    /// <param name="scope">The side of the site.</param>
    internal static Permission GetTemplatesPermission(ThemeDesignScope scope)
        => scope == ThemeDesignScope.Admin
            ? CrestApps.OrchardCore.ThemeDesigner.ThemeDesignerPermissions.ManageAdminTemplates
            : CrestApps.OrchardCore.ThemeDesigner.ThemeDesignerPermissions.ManageTemplates;

    /// <summary>
    /// Gets whether <paramref name="user"/> may change the templates of a side of the site. A template is Liquid, which has
    /// a permission of its own; changing a profile asks for both.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="user">The user.</param>
    /// <param name="scope">The side of the site.</param>
    internal static async Task<bool> CanManageTemplatesAsync(IAuthorizationService authorizationService, ClaimsPrincipal user, ThemeDesignScope scope)
        => await authorizationService.AuthorizeAsync(user, GetTemplatesPermission(scope)) &&
            await authorizationService.AuthorizeAsync(user, LiquidPermissions.ManageLiquidTemplates);

    /// <summary>
    /// Gets whether the caller of the tool may change the templates of a side of the site.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="scope">The side of the site.</param>
    protected static async Task<bool> CanManageTemplatesAsync(IServiceProvider services, ThemeDesignScope scope)
        => AIToolCallerPrincipal.Get(services) is { } user &&
            await CanManageTemplatesAsync(services.GetRequiredService<IAuthorizationService>(), user, scope);

    /// <summary>
    /// What to say when there is no profile to work on.
    /// </summary>
    protected const string NoProfile = "The site has no appearance profile yet. Saving a template, stylesheet or script creates one, and so does createThemeProfile.";

    /// <summary>
    /// Gets the address of the page where people review and publish a profile. Every tool that starts or chooses a profile gives
    /// it, because the address of the profile before it is still in the conversation.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="profileId">The profile, or <see langword="null"/> for the list of the profiles.</param>
    protected static string GetReviewUrl(IServiceProvider services, string profileId)
    {
        var pathBase = services.GetRequiredService<IHttpContextAccessor>().HttpContext?.Request.PathBase;
        var adminPrefix = services.GetRequiredService<IOptions<AdminOptions>>().Value.AdminUrlPrefix;

        return $"{pathBase}/{adminPrefix}/appearance-and-styling" + (string.IsNullOrEmpty(profileId) ? string.Empty : $"/{profileId}");
    }

    /// <summary>
    /// Gets the service that manages the profiles.
    /// </summary>
    /// <param name="services">The request's services.</param>
    protected static IThemeProfileManager GetProfileManager(IServiceProvider services)
        => services.GetRequiredService<IThemeProfileManager>();

    /// <summary>
    /// Gets the service that changes the items of a profile.
    /// </summary>
    /// <param name="services">The request's services.</param>
    protected static IThemeProfileItemManager GetItemManager(IServiceProvider services)
        => services.GetRequiredService<IThemeProfileItemManager>();

    /// <summary>
    /// Renders the page the <c>path</c> argument names, or the preview of the item the <c>contentItemId</c> argument names,
    /// or the home page, as the user sees it.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="arguments">The arguments the model gave.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page, or why there is none.</returns>
    protected static async Task<(ThemePagePreview Preview, string Error)> RenderPageAsync(IServiceProvider services, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var path = ContentItemPreviewLink.ReadPath(arguments);

        await SaveBeforeRequestAsync(services, cancellationToken);

        try
        {
            var preview = await services.GetRequiredService<IThemePagePreviewer>().RenderAsync(path, cancellationToken);

            return (preview, preview is null
                ? "Give the path of a page on this site, starting with a slash, such as /. The user must be signed in."
                : null);
        }
        catch (HttpRequestException ex)
        {
            return (null, $"The page could not be requested: {ex.Message}");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, "The page took too long to render.");
        }
    }

    /// <summary>
    /// Writes what the chat turn changed so far, before a page of this site is requested. The page is rendered in a request of
    /// its own, which doesn't see what isn't written yet, and which waits for a transaction the turn holds until it fails: on
    /// SQLite even a page that only reads with a SQL query needs the one write transaction there is.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    protected static Task SaveBeforeRequestAsync(IServiceProvider services, CancellationToken cancellationToken)
        => AgentToolSession.CommitAsync(services, cancellationToken);

    /// <summary>
    /// What to say when a page isn't there, which is also how the site answers for one that isn't published.
    /// </summary>
    /// <param name="preview">The page.</param>
    /// <returns>The hint, or <see langword="null"/> when the page is there.</returns>
    protected static string GetMissingPageHint(ThemePagePreview preview)
        => preview.StatusCode == 404
            ? "No published page has this address. To see a draft, call again with its contentItemId instead of a path; searchForContentItems and checkSitePages give the IDs. When the content item doesn't exist yet, it must be created first."
            : null;

    /// <summary>
    /// Gets whether the front end of a profile is a new theme: its Layout leaves out what the theme's own one loads.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="profile">The profile, or <see langword="null"/>.</param>
    /// <param name="scope">The side of the site.</param>
    protected static async Task<bool> IsNewThemeAsync(IServiceProvider services, ThemeProfile profile, ThemeDesignScope scope = ThemeDesignScope.Site)
    {
        if (new ThemeProfileContent(profile?.Items).FindTemplate(scope, "Layout") is not { Hidden: false } layout)
        {
            return false;
        }

        var themeLayout = await services.GetRequiredService<IThemeShapeExplorer>().GetShapeSourceAsync(scope, "Layout");

        return ThemeTemplateReview.IsNewTheme(themeLayout?.Content, layout.Content);
    }

    /// <summary>
    /// Lists the templates of a page a new theme still has to replace. The stylesheet of a starter design styles what modules
    /// draw, so only a theme's own templates are left then.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="profile">The profile the page was rendered with.</param>
    /// <param name="preview">The page.</param>
    private protected static IEnumerable<(string Name, string Source)> FindTemplatesToReplace(IServiceProvider services, ThemeProfile profile, ThemePagePreview preview)
    {
        var extensions = services.GetRequiredService<IExtensionManager>();

        return ThemeTemplateReview.FindTemplatesToReplace(preview, profile?.StarterDesign is null ? null : IsOfTheme);

        // A file's source is Areas/{id}/Views/...
        bool IsOfTheme(string source)
            => source.Split('/') is [_, var id, ..] && extensions.GetExtension(id) is { Exists: true } extension && extension.Manifest.IsTheme();
    }

    /// <summary>
    /// Finds a profile by its name or identifier.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="name">The name or identifier.</param>
    /// <returns>The profile, or <see langword="null"/>.</returns>
    protected static async Task<ThemeProfileSummary> FindProfileAsync(IServiceProvider services, string name)
    {
        var profiles = await GetProfileManager(services).ListAsync();

        return profiles.FirstOrDefault(profile => string.Equals(profile.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? profiles.FirstOrDefault(profile => profile.ProfileId == name.Trim());
    }

    /// <summary>
    /// Says that there is no profile by a name.
    /// </summary>
    /// <param name="name">The name.</param>
    protected static string NoSuchProfile(string name)
        => $"There is no profile named '{name}'. getThemeDesignOverview lists the profiles.";

    /// <summary>
    /// Saves an item into the profile the user works on, creating a profile the user previews when the site has none.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="item">The item.</param>
    /// <param name="revision">The revision the model read, or <see langword="null"/>.</param>
    /// <returns>The outcome, and the profile the item went into.</returns>
    protected static async Task<(ThemeDesignResult Result, ThemeProfile Profile)> SaveItemAsync(IServiceProvider services, ThemeProfileItem item, string revision)
    {
        var manager = GetProfileManager(services);
        var profile = await manager.GetCurrentAsync();

        if (profile is null)
        {
            var created = await manager.CreateAsync("New design", null);

            if (!created.Succeeded)
            {
                return (created, null);
            }

            await manager.SetPreviewAsync(created.Id);

            profile = await manager.GetAsync(created.Id);
        }

        // A person who works on the same profile must not lose a change the model never read.
        var existing = profile.Items.Find(other => other.ItemId == item.ItemId);
        var userId = AIToolCallerPrincipal.Get(services)?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrEmpty(revision) && !string.IsNullOrEmpty(existing?.ModifiedById) && existing.ModifiedById != userId)
        {
            return (ThemeDesignResult.Conflict($"{existing.ModifiedBy} changed '{existing.Name}' last. Read it first, keep what they did unless the user says otherwise, and save again with its revision."), profile);
        }

        return (await GetItemManager(services).SaveAsync(profile.ProfileId, item, revision), profile);
    }

    /// <summary>
    /// Takes an item out of the profile the user works on, or makes the profile leave out what the site has of its own.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The name.</param>
    protected static async Task<string> RemoveItemAsync(IServiceProvider services, string kind, string name)
    {
        var items = GetItemManager(services);
        var profile = await GetProfileManager(services).GetCurrentAsync();
        var item = profile is null ? null : new ThemeProfileContent(profile.Items).Find(kind, name);

        if (item is { Hidden: true })
        {
            return $"The profile '{profile.Name}' leaves out '{item.Name}' already.";
        }

        var siteItem = await items.GetSiteItemAsync(kind, name);

        if (item is not null)
        {
            return Report(
                await items.RemoveAsync(profile.ProfileId, item.ItemId),
                $"'{item.Name}' is taken out of the profile '{profile.Name}'." +
                    (siteItem is null ? string.Empty : " The site has one of its own by this name, which shows with the profile now. Remove it again to leave that out too."));
        }

        if (siteItem is null)
        {
            return $"Neither the profile nor the site has '{name}'.";
        }

        return profile is null
            ? NoProfile
            : Report(await items.HideAsync(profile.ProfileId, siteItem.Kind, siteItem.Name), $"The profile '{profile.Name}' leaves out the site's own '{siteItem.Name}'.");
    }

    /// <summary>
    /// Lists items of the profile the user works on, and what the site has of its own underneath.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="predicate">Which ones to list.</param>
    protected static async Task<IReadOnlyList<object>> ListItemsAsync(IServiceProvider services, Func<ThemeProfileItemRow, bool> predicate)
    {
        var profile = await GetProfileManager(services).GetCurrentAsync();
        var rows = await GetItemManager(services).ListAsync(profile?.ProfileId);

        return rows
            .Where(predicate)
            .Select(row => (object)new
            {
                row.Item.Kind,
                row.Item.Name,
                row.Item.Description,
                From = row.IsInProfile ? "profile" : "site",
                LeftOut = row.Item.Hidden ? true : (bool?)null,
                ReplacesSiteItem = row.IsInProfile && row.IsOnSite && !row.Item.Hidden ? true : (bool?)null,
                SinceLastPublished = row.Status,
                Resource = row.Item.Resource is null ? null : DescribeSettings(row.Item.Resource),
            })
            .ToArray();
    }

    /// <summary>
    /// Describes an item as the profile the user works on has it, as it was last published and as the site has it.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The name.</param>
    /// <returns>The JSON, or <see langword="null"/> when neither has it.</returns>
    protected static async Task<string> DescribeItemAsync(IServiceProvider services, string kind, string name)
    {
        var items = GetItemManager(services);
        var profile = await GetProfileManager(services).GetCurrentAsync();
        var item = profile is null ? null : new ThemeProfileContent(profile.Items).Find(kind, name);
        var siteItem = await items.GetSiteItemAsync(kind, name);

        if (item is null && siteItem is null)
        {
            return null;
        }

        var published = item is null ? null : await items.GetPublishedAsync(profile.ProfileId, item.ItemId);
        var isChanged = published is not null && published.GetFingerprint() != item.GetFingerprint();

        return Serialize(new
        {
            profile = profile?.Name,
            inProfile = item is null ? null : Describe(item),
            lastPublished = isChanged ? Describe(published) : null,
            siteOwn = siteItem is null ? null : Describe(siteItem),
        });
    }

    private static object Describe(ThemeProfileItem item)
        => item.Hidden
            ? new { item.Name, LeftOut = true, item.Revision }
            : new
            {
                item.Kind,
                item.Name,
                item.Description,
                item.Revision,
                item.ModifiedBy,
                Resource = item.Resource is null ? null : DescribeSettings(item.Resource),
                Content = item.Resource?.Content ?? item.Content,
            };

    private static object DescribeSettings(SiteResource resource)
        => new
        {
            resource.Target,
            resource.Themes,
            resource.Placement,
            resource.Location,
            resource.Dependencies,
            resource.Position,
            resource.Minify,
            resource.Enabled,
        };
}
