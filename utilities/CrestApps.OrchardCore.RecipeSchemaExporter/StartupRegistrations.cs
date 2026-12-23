using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.RecipeSchemaExporter;

/// <summary>
/// Reads the schema definitions the module startups register through a factory, such as
/// <c>AddRecordsDeploymentStepSchema(...)</c>. Their arguments are only known to the startup, so they can't be created
/// from their type alone.
/// </summary>
internal static class StartupRegistrations
{
    private static readonly Lazy<IReadOnlyList<ServiceDescriptor>> _descriptors = new(LoadDescriptors);

    /// <summary>
    /// Returns the instances of <typeparamref name="TDefinition"/> the module startups register through a factory.
    /// </summary>
    /// <typeparam name="TDefinition">The schema definition contract.</typeparam>
    public static IReadOnlyList<TDefinition> GetFactoryDefinitions<TDefinition>()
        where TDefinition : class
        => _descriptors.Value
            .Where(descriptor => descriptor.ServiceType == typeof(TDefinition))
            .Select(descriptor => (TDefinition)descriptor.ImplementationFactory(null))
            .ToArray();

    /// <summary>
    /// Creates the definitions of <typeparamref name="TDefinition"/>: the types that describe themselves, and the ones
    /// a startup creates with its own arguments.
    /// </summary>
    /// <typeparam name="TDefinition">The schema definition contract.</typeparam>
    public static IReadOnlyList<TDefinition> CreateDefinitions<TDefinition>()
        where TDefinition : class
    {
        var fromFactories = GetFactoryDefinitions<TDefinition>();
        var factoryTypes = fromFactories.Select(definition => definition.GetType()).ToHashSet();

        return SchemaTypeCatalog.GetImplementations(typeof(TDefinition))
            .Where(type => !factoryTypes.Contains(type))
            .Select(type => (TDefinition)SchemaTypeCatalog.Create(type, null))
            .Concat(fromFactories)
            .ToArray();
    }

    private static List<ServiceDescriptor> LoadDescriptors()
    {
        var descriptors = new List<ServiceDescriptor>();

        // Many startups localize the names they register. The localizers return the text itself.
        using var startupServices = new ServiceCollection()
            .AddLogging()
            .AddLocalization()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddSingleton<IShellConfiguration>(new ShellConfiguration())
            .BuildServiceProvider();

        foreach (var type in SchemaTypeCatalog.GetImplementations(typeof(StartupBase)))
        {
            var services = new ServiceCollection();

            try
            {
                ((StartupBase)SchemaTypeCatalog.Create(type, startupServices)).ConfigureServices(services);
            }
            catch (Exception exception)
            {
                // A startup can need a tenant. What it registered before that is kept, and the warning shows what may be missing.
                Console.WriteLine($"Warning: the startup '{type.FullName}' could not register its services: {(exception.InnerException ?? exception).Message}");
            }

            descriptors.AddRange(services.Where(descriptor => !descriptor.IsKeyedService && descriptor.ImplementationFactory is not null));
        }

        return descriptors;
    }
}
