using System.Security.Cryptography;
using CrestApps.OrchardCore.TenantHierarchy.Core.Guards;
using CrestApps.OrchardCore.TenantHierarchy.Core.Provisioning;
using CrestApps.OrchardCore.TenantHierarchy.Core.Telemetry;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Abstractions.Setup;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;
using OrchardCore.Environment.Shell.Removing;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using OrchardCore.Security.Services;
using OrchardCore.Settings;
using OrchardCore.Setup.Services;
using OrchardCore.Users;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Services;

public sealed partial class TenantHierarchyBroker
{
    /// <inheritdoc/>
    public Task<TenantHierarchyResult> CreateChildSettingsAsync(string entryId, ChildDatabaseProvisioningResult database)
        => TenantHierarchyTelemetry.MeasureChildOperationAsync(TenantHierarchyTelemetry.OperationCreate, entryId, () => CreateChildSettingsCoreAsync(entryId, database));

    private async Task<TenantHierarchyResult> CreateChildSettingsCoreAsync(string entryId, ChildDatabaseProvisioningResult database)
    {
        ArgumentNullException.ThrowIfNull(database);

        EnsureParent();

        var store = GetEntryStore();
        var entry = await store.FindByEntryIdAsync(entryId);

        if (entry is null || entry.Status != ChildTenantStatus.Provisioning || !string.IsNullOrEmpty(entry.TenantId))
        {
            return NotFound();
        }

        if (_shellHost is GuardedShellHost guarded && guarded.Inner.TryGetSettings(entry.TenantName, out _))
        {
            return TenantHierarchyResult.Failure(S["The new {0} could not be created. Try again.", GetChildLabel()]);
        }

        var policy = _shellSettings.GetParentPolicy();
        var (planResult, plan) = await PreparePlanAsync(entry.Plan, CancellationToken.None);

        if (!planResult.Succeeded)
        {
            return planResult;
        }

        entry.Plan = plan;

        using var child = _shellSettingsManager
            .CreateDefaultSettings()
            .AsUninitialized()
            .AsDisposable();

        child.Name = entry.TenantName;
        child.RequestUrlHost = entry.Host;
        child.RequestUrlPrefix = string.Empty;
        child[TenantHierarchyConstants.SettingsKeys.Category] = _shellSettings.GetHierarchyDisplayName();
        child[TenantHierarchyConstants.SettingsKeys.Description] = entry.DisplayName;
        child["DatabaseProvider"] = database.DatabaseProvider;
        child["ConnectionString"] = database.ConnectionString;
        child["TablePrefix"] = database.TablePrefix;
        child["Schema"] = database.Schema;
        child["DatabaseName"] = database.DatabaseName;
        child["Secret"] = Guid.NewGuid().ToString();
        child["RecipeName"] = entry.RecipeName;
        child[TenantHierarchyConstants.SettingsKeys.Role] = TenantHierarchyConstants.Roles.Child;
        child[TenantHierarchyConstants.SettingsKeys.ParentTenantId] = _shellSettings.TenantId;
        child[TenantHierarchyConstants.SettingsKeys.ParentTenant] = _shellSettings.Name;
        child[TenantHierarchyConstants.SettingsKeys.Slug] = entry.Slug;
        child[TenantHierarchyConstants.SettingsKeys.EntryId] = entry.EntryId;
        child[TenantHierarchyConstants.SettingsKeys.DatabaseStrategy] = entry.DatabaseStrategy.ToString();
        child[TenantHierarchyConstants.SettingsKeys.DatabasePool] = entry.DatabasePool;
        child[TenantHierarchyConstants.SettingsKeys.ProvisionedResource] = entry.ProvisionedResource;
        TenantHierarchySettingsWriter.WriteChildPolicy(child, policy);
        TenantHierarchySettingsWriter.WritePlan(child, plan);

        // The Child feature is forced on only after setup: a feature listed in the configuration is part of every
        // shell, including the minimal shell setup starts with, which cannot run the Users feature it depends on.
        await RunForAsync(child.Name, () => _shellHost.UpdateShellSettingsAsync(child));

        entry.TenantId = child.TenantId;
        await store.SaveAsync(entry);

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "Parent tenant '{ParentTenant}' ({ParentTenantId}) created child tenant '{ChildTenant}' ({ChildTenantId}).",
                _shellSettings.Name,
                _shellSettings.TenantId,
                child.Name,
                child.TenantId);
        }

        return TenantHierarchyResult.Success;
    }

    /// <inheritdoc/>
    public Task<TenantHierarchyResult> SetupChildAsync(string entryId)
        => TenantHierarchyTelemetry.MeasureChildOperationAsync(TenantHierarchyTelemetry.OperationSetup, entryId, () => SetupChildCoreAsync(entryId));

    private async Task<TenantHierarchyResult> SetupChildCoreAsync(string entryId)
    {
        EnsureParent();

        var store = GetEntryStore();
        var (entry, child) = await ResolveChildAsync(entryId);

        if (child?.IsRunning() == true && (entry.Status == ChildTenantStatus.Provisioning || entry.IsSetupAccountOpen))
        {
            // The setup was interrupted after the tenant started, or the site was turned on before its setup account was
            // turned off.
            return await FinishSetupAsync(store, entryId, child.Name);
        }

        if (child?.IsDisabled() == true && entry.Status == ChildTenantStatus.Provisioning)
        {
            // The tenant started, so its site exists, and was suspended before the setup was finished. A suspended tenant
            // runs no code: its setup account is turned off once it runs, whoever turns it on.
            TenantHierarchySettingsWriter.EnsureAlwaysEnabledFeature(child, TenantHierarchyConstants.Features.Child);
            await UpdateSettingsAsync(store, entry, child);
            entry.Status = ChildTenantStatus.Ready;
            entry.Error = null;
            entry.IsSetupAccountOpen = true;
            await store.SaveAsync(entry);

            return TenantHierarchyResult.Success;
        }

        if (child is null || !child.IsUninitialized())
        {
            return NotFound();
        }

        var setupService = _serviceProvider.GetRequiredService<ISetupService>();
        var recipe = (await setupService.GetSetupRecipesAsync())
            .FirstOrDefault(candidate => string.Equals(candidate.Name, entry.RecipeName, StringComparison.OrdinalIgnoreCase));

        if (recipe is null)
        {
            return await FailSetupAsync(store, entryId, S["The setup recipe '{0}' is not available.", entry.RecipeName]);
        }

        var bootstrapPassword = CreateBootstrapPassword();
        var connectionString = child["ConnectionString"];
        var tenantName = child.Name;
        var userName = $"{BootstrapUserPrefix}{RandomNumberGenerator.GetString("abcdefghijklmnopqrstuvwxyz0123456789", 10)}";
        var setupContext = new SetupContext
        {
            ShellSettings = child,
            EnabledFeatures = null,
            Errors = new Dictionary<string, string>(),
            Recipe = recipe,
            Properties = new Dictionary<string, object>
            {
                { SetupConstants.SiteName, entry.DisplayName },
                { SetupConstants.AdminUsername, userName },
                { SetupConstants.AdminEmail, $"{userName}@bootstrap.invalid" },
                { SetupConstants.AdminPassword, bootstrapPassword },
                { SetupConstants.SiteTimeZone, await GetParentTimeZoneAsync() },
                { SetupConstants.DatabaseProvider, child["DatabaseProvider"] },
                { SetupConstants.DatabaseConnectionString, child["ConnectionString"] },
                { SetupConstants.DatabaseTablePrefix, child["TablePrefix"] },
                { SetupConstants.DatabaseSchema, child["Schema"] },
                { SetupConstants.DatabaseName, child["DatabaseName"] },
            },
        };

        var temporaryHttpContext = false;

        if (_httpContextAccessor.HttpContext is null && ShellScope.Context is not null)
        {
            // Setup records the recipe environment on the current HTTP context, which a background job may not have.
            _httpContextAccessor.HttpContext = ShellScope.Context.CreateHttpContext();
            temporaryHttpContext = true;
        }

        // A setup takes a while. The session of the parent does not keep a transaction open that long, so other requests can
        // save meanwhile, also on a database with a single writer. The entry says that there is a setup account before the
        // tenant can run with it.
        entry.IsSetupAccountOpen = true;
        await store.SaveAsync(entry);
        await store.SaveChangesAsync();

        try
        {
            await RunForAsync(child.Name, () => setupService.SetupAsync(setupContext));
        }
        catch (Exception ex) when (!ex.IsFatal())
        {
            _logger.LogError(
                "The setup of child tenant '{ChildTenant}' of parent tenant '{ParentTenant}' failed: {Error}",
                tenantName,
                _shellSettings.Name,
                SecretRedactor.Describe(ex, connectionString, bootstrapPassword));
            setupContext.Errors[string.Empty] = S["An unexpected error occurred during the setup."];
        }
        finally
        {
            if (temporaryHttpContext)
            {
                _httpContextAccessor.HttpContext = null;
            }
        }

        // An error after the tenant started, such as one of an event handler, leaves a running tenant with an enabled setup
        // account, so the setup is finished instead of given up.
        if (setupContext.Errors.Count > 0 && !(_shellHost.TryGetSettings(tenantName, out var current) && current.IsRunning()))
        {
            // The reason is shown to people, recorded in the audit trail and given to workflows.
            return await FailSetupAsync(store, entryId, SecretRedactor.Redact(string.Join(' ', setupContext.Errors.Values), connectionString, bootstrapPassword));
        }

        return await FinishSetupAsync(store, entryId, tenantName);
    }

    // What follows once the tenant runs. Every step can be repeated, and the child tenant is not ready before the last one,
    // so a setup that is interrupted here is finished by the next one.
    private async Task<TenantHierarchyResult> FinishSetupAsync(ChildTenantEntryStore store, string entryId, string tenantName)
    {
        if (_shellHost.TryGetSettings(tenantName, out var setUp))
        {
            TenantHierarchySettingsWriter.EnsureAlwaysEnabledFeature(setUp, TenantHierarchyConstants.Features.Child);
            await RunForAsync(setUp.Name, () => _shellHost.UpdateShellSettingsAsync(setUp));
        }

        // The first start of a tenant can take longer than a call waits. It goes on meanwhile, so a repeat succeeds.
        var isTimedOut = false;
        var bootstrapUserId = _shellHost.TryGetSettings(tenantName, out var running)
            ? await InScopeAsync(running, DisableBootstrapUsersAsync, ex => isTimedOut = ex is TimeoutException)
            : null;

        if (bootstrapUserId is null)
        {
            if (isTimedOut)
            {
                return TenantHierarchyResult.Busy(S["The {0} is still starting for the first time. Try again in a moment.", GetChildLabel()]);
            }

            // The entry stays as it is, so the maintenance task or a repeated request tries again.
            return TenantHierarchyResult.Failure(S["The setup of the {0} is not finished yet, because its setup account could not be turned off. It is tried again in a few minutes.", GetChildLabel()]);
        }

        var entry = await ReloadEntryAsync(store, entryId);

        if (entry is null)
        {
            return NotFound();
        }

        if (bootstrapUserId.Length > 0)
        {
            entry.BootstrapUserId = bootstrapUserId;
        }

        entry.IsSetupAccountOpen = false;

        // One whose removal is scheduled or began keeps that status.
        if (entry.Status is ChildTenantStatus.Provisioning or ChildTenantStatus.Failed)
        {
            entry.Status = ChildTenantStatus.Ready;
            entry.Error = null;
        }

        await store.SaveAsync(entry);

        return TenantHierarchyResult.Success;
    }

    /// <summary>
    /// Turns off the administrator that exists only because setup needs one. It is found by its name, which nobody else
    /// has, so an account of a setup that was interrupted before its identifier was stored is found too. It is changed
    /// directly in the store, so no handler of the child tenant runs with the parent user's request.
    /// </summary>
    /// <returns>The identifier of the account, or an empty string when the child tenant has none.</returns>
    private static async Task<string> DisableBootstrapUsersAsync(IServiceProvider services)
    {
        var session = services.GetRequiredService<ISession>();
        var prefix = BootstrapUserPrefix.ToUpperInvariant();
        var users = await session.Query<User, UserIndex>(index => index.NormalizedUserName.StartsWith(prefix)).ListAsync();
        var userId = string.Empty;

        foreach (var user in users)
        {
            user.IsEnabled = false;
            await session.SaveAsync(user);
            userId = user.UserId;
        }

        // Saved here, so a failure to save is a failure to turn the account off.
        await session.SaveChangesAsync();

        return userId;
    }

    private static async Task<TenantHierarchyResult> FailSetupAsync(ChildTenantEntryStore store, string entryId, string error)
    {
        var entry = await ReloadEntryAsync(store, entryId);

        if (entry is null)
        {
            return TenantHierarchyResult.Failure(error);
        }

        // The tenant never ran, so nobody can sign in to it.
        entry.IsSetupAccountOpen = false;
        entry.Status = ChildTenantStatus.Failed;
        entry.Error = error;
        await store.SaveAsync(entry);

        return TenantHierarchyResult.Failure(error);
    }

    private static string CreateBootstrapPassword()
    {
        const string letters = "abcdefghijkmnopqrstuvwxyz";
        const string capitals = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string digits = "23456789";
        const string symbols = "!@#$%^&*-_=+";

        // The password is never stored or shown: the account is disabled right after setup.
        return RandomNumberGenerator.GetString(letters + capitals + digits + symbols, 60) +
            RandomNumberGenerator.GetString(letters, 1) +
            RandomNumberGenerator.GetString(capitals, 1) +
            RandomNumberGenerator.GetString(digits, 1) +
            RandomNumberGenerator.GetString(symbols, 1);
    }
}
