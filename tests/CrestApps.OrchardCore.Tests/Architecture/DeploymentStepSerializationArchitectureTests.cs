using System.IO;
using System.Reflection;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Deployments.Steps;
using CrestApps.OrchardCore.Checkout.Deployments;
using CrestApps.OrchardCore.Shipping.Deployments;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// A deployment plan saves each of its steps with System.Text.Json. The metadata of a step, such as its
/// <c>Category</c> and <c>Title</c>, is declared by the static members of <see cref="IDeploymentStepDescriptor"/>, which
/// are never serialized. An instance member of that name would be: a <c>LocalizationSource</c> holds a
/// <see cref="Type"/>, so saving the plan throws and Admin &gt; Deployment Plans &gt; Add Step answers 500. These guards
/// fail when a CrestApps step serializes either member.
/// </summary>
public sealed class DeploymentStepSerializationArchitectureTests
{
    public static IEnumerable<object[]> DeploymentSteps()
        => DiscoverDeploymentStepTypes().Select(type => new object[] { type });

    [Theory]
    [MemberData(nameof(DeploymentSteps))]
    public void DeploymentStep_SerializesWithoutCategoryOrTitle(Type stepType)
    {
        // Arrange
        var step = (DeploymentStep)Activator.CreateInstance(stepType, nonPublic: true);

        // Act
        var node = JsonSerializer.SerializeToNode(step, stepType);

        // Assert
        Assert.NotNull(node);
        var members = node.AsObject().Select(property => property.Key).ToArray();
        Assert.DoesNotContain(members, member => string.Equals(member, nameof(IDeploymentStepDescriptor.Category), StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(members, member => string.Equals(member, nameof(IDeploymentStepDescriptor.Title), StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [MemberData(nameof(DeploymentSteps))]
    public void DeploymentStep_ReadsAPlanSavedWithItsName(Type stepType)
    {
        // Earlier versions of Orchard Core saved the name with each step; it is a static member now.
        // Act
        var step = (DeploymentStep)JsonSerializer.Deserialize("""{"Id":"step-1","Name":"Saved"}""", stepType, JOptions.Default);

        // Assert
        Assert.Equal("step-1", step.Id);
    }

    [Fact]
    public void KnownDeploymentSteps_AreCovered()
    {
        // Guards the discovery itself, so a refactor that stops finding steps cannot make the theory vacuous.
        var discovered = DiscoverDeploymentStepTypes().ToArray();

        Assert.Contains(typeof(AIPersonaDeploymentStep), discovered);
        Assert.Contains(typeof(CouponsDeploymentStep), discovered);
        Assert.Contains(typeof(ShippingZonesDeploymentStep), discovered);
    }

    private static IEnumerable<Type> DiscoverDeploymentStepTypes()
    {
        // Touch the known step assemblies so their modules are certain to be present in the output.
        _ = typeof(AIPersonaDeploymentStep).Assembly;
        _ = typeof(CouponsDeploymentStep).Assembly;
        _ = typeof(ShippingZonesDeploymentStep).Assembly;

        var testAssemblyName = typeof(DeploymentStepSerializationArchitectureTests).Assembly.GetName().Name;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Directory.EnumerateFiles(AppContext.BaseDirectory, "CrestApps.OrchardCore.*.dll").Order(StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileNameWithoutExtension(path);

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
                if (type.IsAbstract
                    || type.ContainsGenericParameters
                    || !typeof(DeploymentStep).IsAssignableFrom(type)
                    || type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, Type.EmptyTypes) is null)
                {
                    continue;
                }

                yield return type;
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
