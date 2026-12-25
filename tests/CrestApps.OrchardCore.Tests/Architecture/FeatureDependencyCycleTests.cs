using System.Collections.Immutable;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// No feature depends on itself through its manifest dependencies: Orchard Core can't order the features of a cycle, so
/// enabling one of them fails or enables them in the wrong order. The <c>[Module]</c>, <c>[Feature]</c> and <c>[Theme]</c>
/// attributes are read from the compiled module and theme assemblies, so feature ids written as constants are resolved.
/// Dependencies on Orchard Core features are kept out of the graph: Orchard Core's features never depend on ours.
/// </summary>
public sealed class FeatureDependencyCycleTests
{
    private const string ManifestNamespace = "OrchardCore.Modules.Manifest";

    [Fact]
    public void NoFeature_DependsOnItselfThroughItsDependencies()
    {
        // Arrange
        var (graph, assemblies) = ReadFeatureGraph();

        // Act
        var cycle = FindCycle(graph);

        // Assert
        Assert.True(assemblies > 90, $"Only {assemblies} module and theme assemblies were found; the scan no longer finds the build output.");
        Assert.True(graph.Count > 150, $"Only {graph.Count} features were read; the manifests are no longer decoded.");
        Assert.True(cycle is null, "These features depend on each other in a cycle, which Orchard Core can't enable: " + (cycle is null ? null : string.Join(" -> ", cycle)) + ".");
    }

    [Fact]
    public void FindCycle_FindsACycle_AndNoneInAChain()
    {
        // Arrange
        var chain = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["A"] = ["B"],
            ["B"] = ["C", "OrchardCore.Admin"],
            ["C"] = [],
        };
        var cyclic = new Dictionary<string, IReadOnlyList<string>>(chain, StringComparer.Ordinal)
        {
            ["C"] = ["A"],
        };

        // Act
        var none = FindCycle(chain);
        var found = FindCycle(cyclic);

        // Assert
        Assert.Null(none);
        Assert.Equal(["A", "B", "C", "A"], found);
    }

    /// <summary>
    /// Finds one cycle in a dependency graph, as the features in order with the first repeated at the end. Dependencies
    /// that are not in the graph (Orchard Core's features) are ignored.
    /// </summary>
    internal static IReadOnlyList<string> FindCycle(IReadOnlyDictionary<string, IReadOnlyList<string>> graph)
    {
        var done = new HashSet<string>(StringComparer.Ordinal);
        var path = new List<string>();
        var onPath = new HashSet<string>(StringComparer.Ordinal);

        foreach (var feature in graph.Keys.Order(StringComparer.Ordinal))
        {
            if (Visit(feature) is { } cycle)
            {
                return cycle;
            }
        }

        return null;

        IReadOnlyList<string> Visit(string feature)
        {
            if (onPath.Contains(feature))
            {
                return [.. path.Skip(path.IndexOf(feature)), feature];
            }

            if (!done.Add(feature))
            {
                return null;
            }

            path.Add(feature);
            onPath.Add(feature);

            foreach (var dependency in graph[feature])
            {
                if (graph.ContainsKey(dependency) && Visit(dependency) is { } cycle)
                {
                    return cycle;
                }
            }

            path.RemoveAt(path.Count - 1);
            onPath.Remove(feature);

            return null;
        }
    }

    private static (Dictionary<string, IReadOnlyList<string>> Graph, int Assemblies) ReadFeatureGraph()
    {
        var sourceRoot = Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "src");
        var graph = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var assemblies = 0;

        foreach (var layer in new[] { "Modules", "Themes" })
        {
            foreach (var directory in Directory.EnumerateDirectories(Path.Combine(sourceRoot, layer)))
            {
                var name = Path.GetFileName(directory);

                if (!File.Exists(Path.Combine(directory, name + ".csproj")) || LayeringRatchetTests.FindBuiltAssembly(layer, name) is not { } path)
                {
                    continue;
                }

                assemblies++;

                foreach (var (id, dependencies) in ReadFeatures(path, name))
                {
                    graph[id] = graph.TryGetValue(id, out var known) ? [.. known, .. dependencies] : dependencies;
                }
            }
        }

        return (graph, assemblies);
    }

    private static List<(string Id, IReadOnlyList<string> Dependencies)> ReadFeatures(string path, string assemblyName)
    {
        using var stream = File.OpenRead(path);
        using var peReader = new PEReader(stream);
        var metadata = peReader.GetMetadataReader();
        var features = new List<(string Id, IReadOnlyList<string> Dependencies)>();

        foreach (var handle in metadata.GetAssemblyDefinition().GetCustomAttributes())
        {
            var attribute = metadata.GetCustomAttribute(handle);
            var kind = AttributeName(metadata, attribute);

            if (kind is not ("ModuleAttribute" or "FeatureAttribute" or "ThemeAttribute"))
            {
                continue;
            }

            var value = attribute.DecodeValue(new StringTypeProvider());
            string id = null;
            var dependencies = new List<string>();

            foreach (var argument in value.NamedArguments)
            {
                if (argument.Name == "Id" && argument.Value is string text)
                {
                    id = text;
                }
                else if (argument.Name == "Dependencies" && argument.Value is ImmutableArray<CustomAttributeTypedArgument<string>> items)
                {
                    dependencies.AddRange(items.Select(item => item.Value as string).Where(item => !string.IsNullOrEmpty(item)));
                }
            }

            // A module or theme without an id is the feature named after its assembly.
            id ??= kind == "FeatureAttribute" ? null : assemblyName;

            if (!string.IsNullOrEmpty(id))
            {
                features.Add((id, dependencies));
            }
        }

        return features;
    }

    private static string AttributeName(MetadataReader metadata, CustomAttribute attribute)
    {
        if (attribute.Constructor.Kind != HandleKind.MemberReference)
        {
            return null;
        }

        var parent = metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;

        if (parent.Kind != HandleKind.TypeReference)
        {
            return null;
        }

        var type = metadata.GetTypeReference((TypeReferenceHandle)parent);

        return metadata.GetString(type.Namespace) == ManifestNamespace ? metadata.GetString(type.Name) : null;
    }

    /// <summary>
    /// Names attribute argument types well enough to decode the manifest attributes: strings, string arrays, booleans
    /// and numbers. An enum argument is read as its underlying int.
    /// </summary>
    private sealed class StringTypeProvider : ICustomAttributeTypeProvider<string>
    {
        public string GetPrimitiveType(PrimitiveTypeCode typeCode)
            => typeCode.ToString();

        public string GetSystemType()
            => "System.Type";

        public string GetSZArrayType(string elementType)
            => elementType + "[]";

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
            => reader.GetString(reader.GetTypeDefinition(handle).Name);

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
            => reader.GetString(reader.GetTypeReference(handle).Name);

        public string GetTypeFromSerializedName(string name)
            => name;

        public PrimitiveTypeCode GetUnderlyingEnumType(string type)
            => PrimitiveTypeCode.Int32;

        public bool IsSystemType(string type)
            => type == "System.Type";
    }
}
