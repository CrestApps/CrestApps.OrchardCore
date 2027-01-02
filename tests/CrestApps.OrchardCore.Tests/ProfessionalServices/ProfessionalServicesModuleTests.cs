using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.ProfessionalServices;
using CrestApps.OrchardCore.ProfessionalServices.Drivers;
using CrestApps.OrchardCore.ProfessionalServices.Models;
using CrestApps.OrchardCore.ProfessionalServices.Services;
using CrestApps.OrchardCore.ProfessionalServices.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.TimeTracker.Models;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Contents;
using OrchardCore.Contents.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.ProfessionalServices;

/// <summary>
/// The Professional Services module: the role templates of its setup recipe, the records the recipe points at, and Settings > Professional services.
/// </summary>
public sealed class ProfessionalServicesModuleTests
{
    private static readonly string[] _roleTemplates =
    [
        "Service Desk Agent",
        "Service Manager",
        "Dispatcher",
        "Field Technician",
        "Project Manager",
        "Resource Manager",
        "Account Manager",
        "Sales",
        "Finance",
        "Executive",
        "Professional Services Administrator",
        "Security Administrator",
        "Portal User",
        "Portal Administrator",
    ];

    // Orchard Core makes these for each securable content type, so no field holds them.
    private static readonly string[] _accountPermissions =
    [
        ContentTypePermissionsHelper.CreateDynamicPermissionOf(CommonPermissions.EditContent.Name, AccountsConstants.ContentTypes.Account).Name,
        ContentTypePermissionsHelper.CreateDynamicPermissionOf(CommonPermissions.PublishContent.Name, AccountsConstants.ContentTypes.Account).Name,
    ];

    [Fact]
    public void RoleTemplates_NoUnknownPermissions()
    {
        // Arrange
        var known = KnownPermissionNames();

        known.UnionWith(_accountPermissions);

        var roles = Step(ReadRecipe(), "Roles")["Roles"].AsArray().OfType<JsonObject>().ToList();

        // Act
        var unknown = roles
            .SelectMany(role => role["Permissions"].AsArray().Select(permission => (Role: role["Name"].GetValue<string>(), Permission: permission.GetValue<string>())))
            .Where(grant => !known.Contains(grant.Permission))
            .Select(grant => $"{grant.Role}: {grant.Permission}")
            .ToList();

        // Assert
        Assert.True(unknown.Count == 0, $"These role templates hold permissions no module defines: {string.Join(", ", unknown)}.");
        Assert.Equal(_roleTemplates, roles.Select(role => role["Name"].GetValue<string>()));
    }

    [Fact]
    public void RoleTemplates_NoneMayEditOrPublishEveryContentType()
    {
        // Arrange
        string[] siteWide = ["EditContent", "PublishContent", "DeleteContent", "EditOwnContent", "PublishOwnContent", "DeleteOwnContent"];
        var roles = Step(ReadRecipe(), "Roles")["Roles"].AsArray().OfType<JsonObject>()
            .ToDictionary(role => role["Name"].GetValue<string>(), role => role["Permissions"].AsArray().Select(permission => permission.GetValue<string>()).ToHashSet(StringComparer.Ordinal));

        // Act
        var withSiteWide = roles.Where(role => role.Value.Overlaps(siteWide)).Select(role => role.Key).ToList();
        var withAccounts = roles.Where(role => _accountPermissions.All(role.Value.Contains)).Select(role => role.Key).ToList();

        // Assert: a site-wide content permission reaches pages and menus; the two roles that keep accounts get the
        // permissions of that type only.
        Assert.Empty(withSiteWide);
        Assert.Equal(["Account Manager", "Sales"], withAccounts);
    }

    [Fact]
    public void RoleTemplates_CostRatesOnlyForFinanceRoles()
    {
        // Arrange
        var roles = Step(ReadRecipe(), "Roles")["Roles"].AsArray().OfType<JsonObject>();

        // Act
        var withCost = roles
            .Where(role => role["Permissions"].AsArray().Any(permission => permission.GetValue<string>() == "ViewCostRates"))
            .Select(role => role["Name"].GetValue<string>())
            .ToList();

        // Assert
        Assert.Equal(["Finance", "Executive", "Professional Services Administrator"], withCost);
    }

    [Fact]
    public void ProfessionalServicesRecipe_ReferencesOnlyItsOwnRecords()
    {
        // Arrange
        var recipe = ReadRecipe();
        var hours = Step(recipe, "BusinessHoursSchedules")["Schedules"].AsArray().Select(schedule => schedule["ItemId"].GetValue<string>()).ToHashSet();
        var policies = Step(recipe, "ServiceLevelPolicies")["Policies"].AsArray().Select(policy => policy["ItemId"].GetValue<string>()).ToHashSet();
        var desk = Step(recipe, "TicketDesks")["Desks"].AsArray().Single().AsObject();
        var types = Step(recipe, "ContentDefinition")["ContentTypes"].AsArray().Select(type => type["Name"].GetValue<string>()).ToList();
        var roleCodes = Step(recipe, "WorkRoles")["WorkRoles"].AsArray().Select(role => role["Code"].GetValue<string>()).ToHashSet();
        var timeTracker = Step(recipe, "TimeTracker");
        var stageCodes = timeTracker["Stages"].AsArray().Select(stage => stage["code"].GetValue<string>()).ToHashSet();
        var categories = timeTracker["Categories"].AsArray().Select(category => category["name"].GetValue<string>()).ToHashSet();
        var card = Step(recipe, "RateCards")["RateCards"].AsArray().Single().AsObject();

        // Assert
        Assert.Contains(desk["HoursScheduleId"].GetValue<string>(), hours);
        Assert.Contains(desk["ServiceLevelPolicyId"].GetValue<string>(), policies);
        Assert.Equal(["Incident", "ServiceRequest", "Problem"], types);
        Assert.All(
            Step(recipe, "ContentDefinition")["ContentTypes"].AsArray(),
            type => Assert.Equal(desk["ItemId"].GetValue<string>(), type["ContentTypePartDefinitionRecords"].AsArray().Single(part => part["PartName"].GetValue<string>() == "TicketPart")["Settings"]["TicketPartSettings"]["DefaultDeskId"].GetValue<string>()));
        Assert.Equal(["Billable", "Payable"], categories.Order());
        Assert.All(
            timeTracker["Stages"].AsArray(),
            stage => Assert.All(stage["categories"].AsArray(), category => Assert.Contains(category.GetValue<string>(), categories)));
        Assert.All(card["Lines"].AsArray().OfType<JsonObject>(), line =>
        {
            if (line["WorkRoleCode"] is { } role)
            {
                Assert.Contains(role.GetValue<string>(), roleCodes);
            }

            if (line["TimeStageCode"] is { } stage)
            {
                Assert.Contains(stage.GetValue<string>(), stageCodes);
            }
        });
        Assert.Equal(["Bronze", "Gold", "Silver"], Step(recipe, "ServiceLevelPolicies")["Policies"].AsArray().Select(policy => policy["Name"].GetValue<string>()).Order());
        Assert.True(recipe["issetuprecipe"].GetValue<bool>());
        Assert.Equal(ProfessionalServicesConstants.RecipeName, recipe["name"].GetValue<string>());
    }

    [Fact]
    public void ProfessionalServicesRecipe_TurnsOnTheAuditTrailAndTheAccessReview()
    {
        // Arrange
        var recipe = ReadRecipe();
        var features = Step(recipe, "feature")["enable"].AsArray().Select(feature => feature.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        var retention = Step(recipe, "Settings")["AuditTrailTrimmingSettings"]?["RetentionDays"]?.GetValue<int>();
        var administrator = Step(recipe, "Roles")["Roles"].AsArray().OfType<JsonObject>().Single(role => role["Name"].GetValue<string>() == "Security Administrator");

        // Assert: sign-ins and user changes are recorded and kept for more than a year of reviews (WP16-T06).
        Assert.Contains("OrchardCore.AuditTrail", features);
        Assert.Contains("OrchardCore.Users.AuditTrail", features);
        Assert.Contains(global::CrestApps.OrchardCore.Users.UsersConstants.Feature.AccessReview, features);
        Assert.True(retention >= 366, $"The Audit Trail keeps events {retention} days; an access review needs more than a year.");
        Assert.Contains(global::CrestApps.OrchardCore.Users.Core.UserPermissions.ViewAccessReview.Name, administrator["Permissions"].AsArray().Select(permission => permission.GetValue<string>()));
    }

    [Fact]
    public void ProfessionalServicesRecipe_SetsPasswordAndLockoutRules_ThatIdentityApplies()
    {
        // Arrange: the recipe's session policy, read as the Settings step stores it.
        var recipe = ReadRecipe();
        var settings = Step(recipe, "Settings")["SessionPolicySettings"].Deserialize<global::CrestApps.OrchardCore.Users.Models.SessionPolicySettings>();
        var options = new global::Microsoft.AspNetCore.Identity.IdentityOptions();

        // Act
        global::CrestApps.OrchardCore.Users.Services.SessionPolicyIdentityOptions.Apply(settings, options);

        // Assert: longer passwords than Identity's six characters and a longer lockout than its five minutes, with the
        // composition rules Identity asks for by default kept.
        Assert.Equal(10, options.Password.RequiredLength);
        Assert.Equal(4, options.Password.RequiredUniqueChars);
        Assert.True(options.Password.RequireDigit && options.Password.RequireUppercase && options.Password.RequireLowercase && options.Password.RequireNonAlphanumeric);
        Assert.Equal(5, options.Lockout.MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromMinutes(15), options.Lockout.DefaultLockoutTimeSpan);
        Assert.True(options.Lockout.AllowedForNewUsers);
    }

    [Fact]
    public async Task ProfessionalServicesRecipe_RequiresTwoFactorSignIn_OfItsPrivilegedRoles_ThroughOrchardCore()
    {
        // Arrange
        var recipe = ReadRecipe();
        var settingsStep = Step(recipe, "Settings");
        var features = Step(recipe, "feature")["enable"].AsArray().Select(feature => feature.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        var roleNames = Step(recipe, "Roles")["Roles"].AsArray().Select(role => role["Name"].GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        var roleLogin = settingsStep["RoleLoginSettings"].AsObject();
        var schema = (await new global::CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings.RoleLoginSettingsSchema().GetSchemaAsync(TestContext.Current.CancellationToken)).Build();

        // Act
        var settings = roleLogin.Deserialize<global::OrchardCore.Users.Models.RoleLoginSettings>();
        using var document = JsonDocument.Parse(roleLogin.ToJsonString());
        var valid = schema.Evaluate(document.RootElement, new global::Json.Schema.EvaluationOptions { OutputFormat = global::Json.Schema.OutputFormat.Flag }).IsValid;

        // Assert: Orchard Core's own role setting, with the features it needs; the session policy names no one.
        Assert.True(valid);
        Assert.Contains("OrchardCore.Roles", features);
        Assert.Contains("OrchardCore.Users.2FA", features);
        Assert.Contains("OrchardCore.Users.2FA.AuthenticatorApp", features);
        Assert.True(settings.RequireTwoFactorAuthenticationForSpecificRoles);
        Assert.Equal(
            ["Account Manager", "Dispatcher", "Executive", "Finance", "Portal Administrator", "Project Manager", "Professional Services Administrator", "Resource Manager", "Security Administrator", "Service Manager"],
            settings.Roles.Order(StringComparer.OrdinalIgnoreCase));
        Assert.All(settings.Roles, role => Assert.Contains(role, roleNames));
        Assert.DoesNotContain("Administrator", settings.Roles);
        Assert.False(settingsStep["SessionPolicySettings"].AsObject().ContainsKey("TwoFactorPermissions"));
        Assert.False(settingsStep["SessionPolicySettings"].AsObject().ContainsKey("TwoFactorRoles"));
    }

    [Fact]
    public void ServiceAdministration_IsSplitFromSecurityAdministration()
    {
        // Arrange: plan 16.2 splits the service administrator (desks, rates, staff) from the security administrator
        // (users, roles, sign-in and two-factor settings). Managing users reaches every user, the site Administrator's too.
        var roles = Step(ReadRecipe(), "Roles")["Roles"].AsArray().OfType<JsonObject>()
            .ToDictionary(role => role["Name"].GetValue<string>(), role => role["Permissions"].AsArray().Select(permission => permission.GetValue<string>()).ToHashSet(StringComparer.Ordinal));
        string[] security = ["ManageUsers", "ManageRoles", "AssignRoleToUsers", "ManageSessionPolicy", "ViewAccessReview"];

        // Act
        var holders = security.ToDictionary(permission => permission, permission => roles.Where(role => role.Value.Contains(permission)).Select(role => role.Key).ToList());

        // Assert
        Assert.All(holders, holder => Assert.Equal(["Security Administrator"], holder.Value));
        Assert.Contains("ManageAccountTeams", roles["Professional Services Administrator"]);
        Assert.DoesNotContain(roles, role => role.Key != "Professional Services Administrator" && role.Value.Contains("ManageAccountTeams"));
    }

    [Fact]
    public void ThePasswordPolicy_NeverLowersIdentitysDefaults()
    {
        var options = new global::Microsoft.AspNetCore.Identity.IdentityOptions();

        global::CrestApps.OrchardCore.Users.Services.SessionPolicyIdentityOptions.Apply(new global::CrestApps.OrchardCore.Users.Models.SessionPolicySettings { PasswordMinLength = 3, PasswordMinUniqueChars = 0 }, options);

        Assert.Equal(6, options.Password.RequiredLength);
        Assert.Equal(1, options.Password.RequiredUniqueChars);
    }

    [Fact]
    public void ProfessionalServicesRecipe_TurnsOnTheSecurityHeaders()
    {
        // Arrange
        var recipe = ReadRecipe();

        // Act
        var features = Step(recipe, "feature")["enable"].AsArray().Select(feature => feature.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        var security = Step(recipe, "Settings")["SecuritySettings"].AsObject();
        var policy = security["ContentSecurityPolicy"].AsObject();

        // Assert: Orchard Core's Security feature sends these on every response; the integration test reads them.
        Assert.Contains("OrchardCore.Security", features);
        Assert.Equal("'self'", policy["frame-ancestors"].GetValue<string>());
        Assert.Equal("'self'", policy["base-uri"].GetValue<string>());
        Assert.Equal("'none'", policy["object-src"].GetValue<string>());
        Assert.Equal("nosniff", security["ContentTypeOptions"].GetValue<string>());
        Assert.Equal("no-referrer", security["ReferrerPolicy"].GetValue<string>());
    }

    [Fact]
    public async Task ProfessionalServicesSettings_RequirePermission()
    {
        // Arrange
        var settings = new ProfessionalServicesSettings { TimeApprovalPeriod = PayFrequency.Weekly };
        var driver = Driver(TestSecurity.Granting());
        var context = PostedFormUpdateModel.CreateContext(new ProfessionalServicesSettingsViewModel
        {
            TimeApprovalPeriod = PayFrequency.Monthly,
        });

        // Act
        var result = await driver.UpdateAsync(new SiteSettings(), settings, context);

        // Assert
        Assert.Null(result);
        Assert.Equal(PayFrequency.Weekly, settings.TimeApprovalPeriod);
    }

    [Theory]
    [InlineData(PayFrequency.Monthly, PayFrequency.Monthly)]
    [InlineData(PayFrequency.SemiMonthly, PayFrequency.SemiMonthly)]
    [InlineData(PayFrequency.Quarterly, PayFrequency.Biweekly)]
    public async Task ProfessionalServicesSettings_WithPermission_SavesAnOfferedPeriod(PayFrequency posted, PayFrequency expected)
    {
        // Arrange
        var settings = new ProfessionalServicesSettings { TimeApprovalPeriod = PayFrequency.Biweekly };
        var driver = Driver(TestSecurity.Granting(ProfessionalServicesPermissions.ManageProfessionalServicesSettings));
        var context = PostedFormUpdateModel.CreateContext(new ProfessionalServicesSettingsViewModel { TimeApprovalPeriod = posted });

        // Act
        await driver.UpdateAsync(new SiteSettings(), settings, context);

        // Assert: a period the editor doesn't offer changes nothing.
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(expected, settings.TimeApprovalPeriod);
    }

    [Fact]
    public async Task ProfessionalServicesSettings_Edit_ShowsThePeriod()
    {
        // Arrange
        var settings = new ProfessionalServicesSettings { TimeApprovalPeriod = PayFrequency.Monthly };
        var driver = Driver(TestSecurity.Granting(ProfessionalServicesPermissions.ManageProfessionalServicesSettings));

        // Act
        var models = await DisplayResultModels.BuildAsync<ProfessionalServicesSettingsViewModel>(driver.Edit(new SiteSettings(), settings, null));

        // Assert
        Assert.Equal(PayFrequency.Monthly, Assert.Single(models).TimeApprovalPeriod);
    }

    // The stored numbers are those the setting always had: 1 every two weeks (from Monday, January 5, 2026), 2 twice a
    // month, 3 monthly.
    [Theory]
    [InlineData(1, "2026-01-05", "2026-01-05", "2026-01-18")]
    [InlineData(1, "2026-01-04", "2025-12-22", "2026-01-04")]
    [InlineData(1, "2026-12-23", "2026-12-21", "2027-01-03")]
    [InlineData(2, "2026-02-15", "2026-02-01", "2026-02-15")]
    [InlineData(2, "2026-02-16", "2026-02-16", "2026-02-28")]
    [InlineData(3, "2026-12-23", "2026-12-01", "2026-12-31")]
    public async Task TimeApprovalPeriod_IsThePayPeriodOfTheStoredSetting(int stored, string date, string start, string end)
    {
        // Arrange
        var provider = PeriodProvider(stored);

        // Act
        var period = await provider.GetPeriodAsync("ann", null, DateOnly.Parse(date, CultureInfo.InvariantCulture), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(new TimeApprovalWindow(DateOnly.Parse(start, CultureInfo.InvariantCulture), DateOnly.Parse(end, CultureInfo.InvariantCulture)), period);
    }

    [Fact]
    public async Task TimeApprovalPeriod_Weekly_LeavesTheWeekToTimeApproval()
    {
        // Arrange
        var provider = PeriodProvider(0);

        // Act
        var period = await provider.GetPeriodAsync("ann", null, new DateOnly(2026, 12, 23), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(period);
    }

    private static ProfessionalServicesTimeApprovalPeriodProvider PeriodProvider(int stored)
    {
        var site = new SiteSettings();

        // A setting saved before the desk stages were removed from it still loads.
        site.Properties[nameof(ProfessionalServicesSettings)] = new JsonObject
        {
            ["DefaultStageByDesk"] = new JsonObject { ["desk-1"] = "stage-1" },
            [nameof(ProfessionalServicesSettings.TimeApprovalPeriod)] = stored,
        };

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        return new ProfessionalServicesTimeApprovalPeriodProvider(siteService.Object);
    }

    private static ProfessionalServicesSettingsDisplayDriver Driver(Microsoft.AspNetCore.Authorization.IAuthorizationService authorization)
        => new(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("pat") } }, authorization);

    private static HashSet<string> KnownPermissionNames()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll"))
        {
            var fileName = Path.GetFileName(file);

            if (!fileName.StartsWith("CrestApps.", StringComparison.Ordinal) && !fileName.StartsWith("OrchardCore.", StringComparison.Ordinal))
            {
                continue;
            }

            Assembly assembly;

            try
            {
                assembly = AssemblyLoadContext.Default.LoadFromAssemblyName(AssemblyName.GetAssemblyName(file));
            }
            catch (Exception exception) when (exception is BadImageFormatException or FileLoadException or FileNotFoundException)
            {
                continue;
            }

            Type[] types;

            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                types = [.. exception.Types.Where(type => type is not null)];
            }

            foreach (var field in types.Where(type => !type.ContainsGenericParameters).SelectMany(type => type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)))
            {
                if (field.FieldType != typeof(Permission))
                {
                    continue;
                }

                try
                {
                    if (field.GetValue(null) is Permission permission)
                    {
                        names.Add(permission.Name);
                    }
                }
                catch (TypeInitializationException)
                {
                    // A type that cannot initialize here defines nothing a role template could rely on.
                }
            }
        }

        return names;
    }

    private static JsonObject Step(JsonObject recipe, string name)
        => recipe["steps"].AsArray().OfType<JsonObject>().Single(step => string.Equals(step["name"].GetValue<string>(), name, StringComparison.OrdinalIgnoreCase));

    private static JsonObject ReadRecipe()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        var path = Path.Combine(directory.FullName, "src", "Modules", "CrestApps.OrchardCore.ProfessionalServices", "Recipes", "professional-services.recipe.json");

        return JsonNode.Parse(File.ReadAllText(path)).AsObject();
    }
}
