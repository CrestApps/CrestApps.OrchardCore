using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.Compliance.Classification;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Core.Security;

/// <summary>
/// The redaction the features log personal data with: it erases, and it leaves the tenant's list of redactors, which
/// Orchard Core's Users Audit Trail keys by type name, and the tenant's own redactor provider as they are.
/// </summary>
public sealed class LogRedactorProviderTests
{
    [Fact]
    public void GetRedactor_ErasesEveryClassification()
    {
        // Arrange
        using var services = new ServiceCollection()
            .AddLogRedaction()
            .BuildServiceProvider();
        var provider = GetLogRedactorProvider(services);

        // Act
        var address = provider.GetRedactor(LogDataClassifications.AddressSet).Redact("+17025550123");
        var other = provider.GetRedactor(new DataClassification("Other", "Name")).Redact("Casey");

        // Assert
        Assert.Empty(address);
        Assert.Empty(other);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddLogRedaction_BesideTheRedactorsOfUsersAuditTrail_AddsNoSecondRedactorOfAType(bool auditTrailFirst)
    {
        // Arrange
        var services = new ServiceCollection();

        if (auditTrailFirst)
        {
            AddUsersAuditTrailRedactors(services);
        }

        // Every one of the features adds it.
        services.AddLogRedaction();
        services.AddLogRedaction();

        if (!auditTrailFirst)
        {
            AddUsersAuditTrailRedactors(services);
        }

        using var provider = services.BuildServiceProvider();

        // Act: what the settings page and the recorder of user events do.
        var redactors = provider.GetServices<Redactor>().Where(redactor => redactor is not null).ToDictionary(redactor => redactor.GetType().Name);

        // Assert
        Assert.Equal([nameof(ErasingRedactor), nameof(NullRedactor)], redactors.Keys.Order());
        Assert.Single(provider.GetKeyedServices<IRedactorProvider>(LogDataClassifications.RedactorProviderKey));
        Assert.Empty(provider.GetServices<IRedactorProvider>());
    }

    private static IRedactorProvider GetLogRedactorProvider(IServiceProvider services)
        => services.GetRequiredKeyedService<IRedactorProvider>(LogDataClassifications.RedactorProviderKey);

    /// <summary>
    /// Registers redactors as Orchard Core's Users Audit Trail startup does: from factories, which hide the type of the
    /// redactor from <c>TryAddEnumerable</c>, and one of them returning <see langword="null"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    private static void AddUsersAuditTrailRedactors(IServiceCollection services)
    {
        services.AddSingleton<Redactor>(_ => NullRedactor.Instance);
        services.AddSingleton<Redactor>(_ => ErasingRedactor.Instance);
        services.AddTransient<Redactor>(_ => null);
    }
}
