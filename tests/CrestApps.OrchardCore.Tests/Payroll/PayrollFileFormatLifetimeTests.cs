using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources.Files;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// A file format is one object for the whole site, so it must be made without the services of a request: every tax file
/// failed when one asked for them.
/// </summary>
public sealed class PayrollFileFormatLifetimeTests
{
    public static TheoryData<Type> Formats
        => [.. typeof(Efw2DataFileFormat).Assembly.GetTypes().Where(type => !type.IsAbstract && typeof(IDataFileFormat).IsAssignableFrom(type))];

    [Theory]
    [MemberData(nameof(Formats))]
    public void AFormat_IsMadeOutsideARequest(Type format)
    {
        var services = new ServiceCollection();

        services.AddDataProtection();
        new UnitedStatesDataSourcesStartup().ConfigureServices(services);
        new CanadaDataSourcesStartup().ConfigureServices(services);

        using var provider = services.BuildServiceProvider(validateScopes: true);

        Assert.NotNull(ActivatorUtilities.CreateInstance(provider, format));
    }
}
