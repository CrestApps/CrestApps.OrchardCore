using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Psa;
using CrestApps.OrchardCore.Psa.Drivers;
using CrestApps.OrchardCore.Psa.Models;
using CrestApps.OrchardCore.Psa.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Contents;
using OrchardCore.Contents.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Psa;

/// <summary>
/// The PSA module: the role templates of its setup recipe, the records the recipe points at, and Settings > PSA.
/// </summary>
public sealed class PsaModuleTests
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
        "PSA Administrator",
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
        Assert.Equal(["Finance", "Executive", "PSA Administrator"], withCost);
    }

    [Fact]
    public void PsaRecipe_ReferencesOnlyItsOwnRecords()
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
        Assert.Equal(PsaConstants.RecipeName, recipe["name"].GetValue<string>());
    }

    [Fact]
    public void PsaRecipe_TurnsOnTheAuditTrailAndTheAccessReview()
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
    public void PsaRecipe_SetsPasswordAndLockoutRules_ThatIdentityApplies()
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
    public async Task PsaRecipe_RequiresTwoFactorSignIn_OfItsPrivilegedRoles_ThroughOrchardCore()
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
            ["Account Manager", "Dispatcher", "Executive", "Finance", "Portal Administrator", "Project Manager", "PSA Administrator", "Resource Manager", "Security Administrator", "Service Manager"],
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
        Assert.Contains("ManageAccountTeams", roles["PSA Administrator"]);
        Assert.DoesNotContain(roles, role => role.Key != "PSA Administrator" && role.Value.Contains("ManageAccountTeams"));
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
    public void PsaRecipe_TurnsOnTheSecurityHeaders()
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
    public async Task PsaSettings_RequirePermission()
    {
        // Arrange
        var settings = new PsaSettings { TimeApprovalPeriod = TimeApprovalPeriod.Weekly };
        var driver = Driver(TestSecurity.Granting());
        var context = PostedFormUpdateModel.CreateContext(new PsaSettingsViewModel
        {
            TimeApprovalPeriod = TimeApprovalPeriod.Monthly,
            Desks = [new PsaDeskStageViewModel { DeskId = "desk-1", StageId = "stage-1" }],
        });

        // Act
        var result = await driver.UpdateAsync(new SiteSettings(), settings, context);

        // Assert
        Assert.Null(result);
        Assert.Equal(TimeApprovalPeriod.Weekly, settings.TimeApprovalPeriod);
        Assert.Empty(settings.DefaultStageByDesk);
    }

    [Fact]
    public async Task PsaSettings_WithPermission_SavesStagePerDeskAndPeriod()
    {
        // Arrange
        var settings = new PsaSettings();
        var driver = Driver(TestSecurity.Granting(PsaPermissions.ManagePsaSettings));
        var context = PostedFormUpdateModel.CreateContext(new PsaSettingsViewModel
        {
            TimeApprovalPeriod = TimeApprovalPeriod.Monthly,
            Desks =
            [
                new PsaDeskStageViewModel { DeskId = "desk-1", StageId = "stage-1" },
                new PsaDeskStageViewModel { DeskId = "desk-unknown", StageId = "stage-1" },
            ],
        });

        // Act
        await driver.UpdateAsync(new SiteSettings(), settings, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(TimeApprovalPeriod.Monthly, settings.TimeApprovalPeriod);
        Assert.Equal(new Dictionary<string, string> { ["desk-1"] = "stage-1" }, settings.DefaultStageByDesk);
    }

    [Fact]
    public async Task PsaSettings_UnknownStage_Refused()
    {
        // Arrange
        var settings = new PsaSettings();
        var driver = Driver(TestSecurity.Granting(PsaPermissions.ManagePsaSettings));
        var context = PostedFormUpdateModel.CreateContext(new PsaSettingsViewModel
        {
            Desks = [new PsaDeskStageViewModel { DeskId = "desk-1", StageId = "stage-gone" }],
        });

        // Act
        await driver.UpdateAsync(new SiteSettings(), settings, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
        Assert.Empty(settings.DefaultStageByDesk);
    }

    [Fact]
    public async Task PsaSettings_Edit_PutsPeriodAndDeskStagesInTheirOwnCards()
    {
        // Arrange
        var settings = new PsaSettings
        {
            TimeApprovalPeriod = TimeApprovalPeriod.Monthly,
            DefaultStageByDesk = new Dictionary<string, string> { ["desk-1"] = "stage-1" },
        };
        var driver = Driver(TestSecurity.Granting(PsaPermissions.ManagePsaSettings));

        // Act
        var models = await DisplayResultModels.BuildAsync<PsaSettingsViewModel>(driver.Edit(new SiteSettings(), settings, null));

        // Assert: one shape per card, the period first, then one label and select per desk.
        Assert.Equal(2, models.Count);
        Assert.Equal(TimeApprovalPeriod.Monthly, models[0].TimeApprovalPeriod);
        Assert.Empty(models[0].Desks);
        var desk = Assert.Single(models[1].Desks);
        Assert.Equal("Service Desk", desk.DeskName);
        Assert.Equal("stage-1", desk.StageId);
        Assert.Equal("stage-1", Assert.Single(models[1].Stages).Value);
    }

    private static PsaSettingsDisplayDriver Driver(Microsoft.AspNetCore.Authorization.IAuthorizationService authorization)
    {
        var desks = new Mock<ICatalog<TicketDesk>>();
        desks.Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult<IReadOnlyCollection<TicketDesk>>([new TicketDesk { ItemId = "desk-1", Name = "Service Desk" }]));

        var stages = new Mock<ITimeStageManager>();
        stages.Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult<IEnumerable<TimeStage>>([new TimeStage { ItemId = "stage-1", Name = "Remote support", Enabled = true }]));

        return new PsaSettingsDisplayDriver(
            desks.Object,
            stages.Object,
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("pat") } },
            authorization,
            RecipeRoundTrip.Localizer<PsaSettingsDisplayDriver>());
    }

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

        var path = Path.Combine(directory.FullName, "src", "Modules", "CrestApps.OrchardCore.Psa", "Recipes", "psa.recipe.json");

        return JsonNode.Parse(File.ReadAllText(path)).AsObject();
    }
}
