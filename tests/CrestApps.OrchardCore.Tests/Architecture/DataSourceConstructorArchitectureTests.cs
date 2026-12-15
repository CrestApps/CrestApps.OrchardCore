using System.IO;
using System.Reflection;
using CrestApps.OrchardCore.Surveys.DataSources;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// <c>services.AddDataSource&lt;TDataSource&gt;()</c> registers a data source as a scoped service, and the data source
/// manager resolves it from the container, which only calls public constructors. A data source whose constructors are
/// all internal registers fine but throws the first time anything asks for it, so code that walks every data source, such
/// as the report data set listing, fails as a whole. This guard fails when a data source in a CrestApps assembly has no
/// public constructor.
/// </summary>
public sealed class DataSourceConstructorArchitectureTests
{
    [Fact]
    public void DataSources_HaveAPublicConstructor()
    {
        // Arrange
        var dataSources = DiscoverDataSources().ToList();

        // Act
        var missing = dataSources
            .Where(type => type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Length == 0)
            .Select(type => type.FullName)
            .Order(StringComparer.Ordinal)
            .ToList();

        // Assert
        Assert.Contains(typeof(SurveysDataSource), dataSources);
        Assert.True(
            missing.Count == 0,
            $"The container can't build these data sources because none of their constructors is public: {string.Join(", ", missing)}. A public constructor on an internal class may take internal parameter types.");
    }

    private static IEnumerable<Type> DiscoverDataSources()
    {
        // Touch a known assembly so it is certain to be present in the output.
        _ = typeof(SurveysDataSource).Assembly;

        var testAssemblyName = typeof(DataSourceConstructorArchitectureTests).Assembly.GetName().Name;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Directory.EnumerateFiles(AppContext.BaseDirectory, "CrestApps.OrchardCore.*.dll").Order(StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileNameWithoutExtension(path);

            // The test assemblies declare data sources of their own.
            if (string.Equals(name, testAssemblyName, StringComparison.OrdinalIgnoreCase) || !seen.Add(name))
            {
                continue;
            }

            Assembly assembly;

            try
            {
                assembly = Assembly.Load(AssemblyName.GetAssemblyName(path));
            }
            catch (Exception exception) when (exception is BadImageFormatException or FileLoadException)
            {
                continue;
            }

            foreach (var type in GetLoadableTypes(assembly))
            {
                if (type.IsClass && !type.IsAbstract && !type.ContainsGenericParameters && typeof(IDataSource).IsAssignableFrom(type))
                {
                    yield return type;
                }
            }
        }
    }

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.Where(type => type is not null);
        }
    }
}
