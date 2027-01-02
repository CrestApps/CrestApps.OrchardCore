using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// Reads what a side declares from its source text. It builds nothing, so it can read a release whose packages are gone.
/// </summary>
internal static partial class SideInventoryReader
{
    private const string ManifestFile = "Manifest.cs";

    /// <summary>
    /// Reads a side.
    /// </summary>
    /// <param name="tree">The files of the side.</param>
    public static SideInventory Read(ISourceTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);

        var paths = tree.ListPaths().Where(path => path.EndsWith(".cs", StringComparison.Ordinal)).ToList();
        var moduleNames = paths
            .Select(path => path.Split('/'))
            .Where(parts => parts.Length == 4 && parts[0] == "src" && parts[1] is "Modules" or "Themes" && parts[3] == ManifestFile)
            .Select(parts => parts[2])
            .ToHashSet(StringComparer.Ordinal);

        var files = tree.Read(paths.Where(path => path.StartsWith("src/", StringComparison.Ordinal)))
            .AsParallel()
            .AsOrdered()
            .Select(file => new ParsedFile(file.Path, (CompilationUnitSyntax)CSharpSyntaxTree.ParseText(file.Text).GetRoot()))
            .ToList();

        var constants = new SourceConstants();
        var types = new SourceTypes();

        foreach (var file in files)
        {
            constants.Add(file.Root);
            types.Add(file.Root);
        }

        var features = files
            .Where(file => file.IsManifest && moduleNames.Contains(file.Project))
            .ToDictionary(file => file.Project, file => ReadFeatures(file, constants), StringComparer.Ordinal);

        var namedBy = ReadTestNames(tree, paths, moduleNames, features, constants, files);

        // A module owns its Abstractions and Core projects. A project of no module, such as a shared library, is a row of its own.
        var projects = files
            .Where(file => file.Project.Length > 0)
            .GroupBy(file => ModuleNames.Owner(file.Project, moduleNames) ?? file.Project, StringComparer.Ordinal)
            .AsParallel()
            .Select(group => ReadModule(group.Key, [.. group], features, namedBy, constants, types))
            .ToLookup(project => moduleNames.Contains(project.Name));

        return new SideInventory(
            projects[true].ToDictionary(module => module.Name, StringComparer.Ordinal),
            projects[false].ToDictionary(library => library.Name, StringComparer.Ordinal));
    }

    private static ModuleEntry ReadModule(
        string name,
        List<ParsedFile> files,
        Dictionary<string, List<FeatureEntry>> features,
        ILookup<string, TestKind> namedBy,
        SourceConstants constants,
        SourceTypes types)
    {
        var declarations = files.SelectMany(file => file.Root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>()).ToList();
        var classes = declarations.OfType<TypeDeclarationSyntax>().Where(type => !SourceTypes.IsAbstract(type) && type is not InterfaceDeclarationSyntax).ToList();

        return new ModuleEntry
        {
            Name = name,
            Features = features.GetValueOrDefault(name) ?? [],
            Migrations = [.. classes
                .Where(type => types.DerivesFrom(type, MigrationReader.BaseClass))
                .DistinctBy(SourceNames.FullName)
                .Select(type => MigrationReader.Read(type, types))
                .OrderBy(migration => migration.ClassName, StringComparer.Ordinal)],
            RecipeSteps = Sorted(classes
                .Where(type => types.DerivesFrom(type, "NamedRecipeStepHandler"))
                .Select(type => ReadRecipeStepName(type, constants))),
            Permissions = Sorted(files.SelectMany(file => ReadPermissions(file.Root, constants))),
            PublicTypes = Sorted(files.SelectMany(file => file.Root.DescendantNodes().OfType<MemberDeclarationSyntax>()).Where(IsPublicType).Select(SourceNames.FullName)),
            NamedBy = [.. namedBy[name].Distinct().Order()],
        };
    }

    private static List<FeatureEntry> ReadFeatures(
        ParsedFile manifest,
        SourceConstants constants)
    {
        var attributes = manifest.Root.AttributeLists.SelectMany(list => list.Attributes).ToList();
        var features = attributes.Where(attribute => SourceNames.SimpleName(attribute.Name) is "Feature" or "FeatureAttribute").ToList();

        // A manifest without features has one: the module itself.
        if (features.Count == 0)
        {
            features = [.. attributes.Where(attribute => SourceNames.SimpleName(attribute.Name) is "Module" or "ModuleAttribute" or "Theme" or "ThemeAttribute")];
        }

        return [.. features
            .Select(feature => new FeatureEntry(
                Argument(feature, "Id") is { } id
                    ? constants.Resolve(id) ?? id.ToString()
                    : manifest.Project,
                Dependencies(Argument(feature, "Dependencies"), constants)))
            .OrderBy(feature => feature.Id, StringComparer.Ordinal)];
    }

    private static List<string> Dependencies(
        ExpressionSyntax value,
        SourceConstants constants)
    {
        IEnumerable<ExpressionSyntax> expressions = value switch
        {
            CollectionExpressionSyntax collection => collection.Elements.OfType<ExpressionElementSyntax>().Select(element => element.Expression),
            ArrayCreationExpressionSyntax { Initializer: not null } array => array.Initializer.Expressions,
            ImplicitArrayCreationExpressionSyntax array => array.Initializer.Expressions,
            _ => [],
        };

        return [.. expressions.Select(expression => constants.Resolve(expression) ?? expression.ToString())];
    }

    private static ExpressionSyntax Argument(
        AttributeSyntax attribute,
        string name)
    {
        return attribute.ArgumentList?.Arguments
            .FirstOrDefault(argument => (argument.NameEquals?.Name ?? argument.NameColon?.Name)?.Identifier.ValueText == name)
            ?.Expression;
    }

    private static string ReadRecipeStepName(
        TypeDeclarationSyntax type,
        SourceConstants constants)
    {
        var arguments = type.Members
            .OfType<ConstructorDeclarationSyntax>()
            .Select(constructor => constructor.Initializer?.ArgumentList)
            .Append(type.BaseList?.Types.OfType<PrimaryConstructorBaseTypeSyntax>().FirstOrDefault()?.ArgumentList)
            .SelectMany(list => list?.Arguments ?? default)
            .Select(argument => constants.Resolve(argument.Expression));

        return arguments.FirstOrDefault(name => name is not null) ?? $"({type.Identifier.ValueText})";
    }

    private static IEnumerable<string> ReadPermissions(
        CompilationUnitSyntax root,
        SourceConstants constants)
    {
        foreach (var creation in root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
        {
            var type = creation switch
            {
                ObjectCreationExpressionSyntax named => named.Type,
                _ when creation.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } } => declaration.Type,
                _ when creation.Parent is EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property } => property.Type,
                _ when creation.Parent is ArrowExpressionClauseSyntax { Parent: PropertyDeclarationSyntax property } => property.Type,
                _ => null,
            };

            if (type is not null &&
                SourceNames.SimpleName(type) is "Permission" or "PermissionTemplate" &&
                creation.ArgumentList?.Arguments.Count > 0 &&
                constants.Resolve(creation.ArgumentList.Arguments[0].Expression) is { } name)
            {
                yield return name;
            }
        }
    }

    private static bool IsPublicType(MemberDeclarationSyntax type)
    {
        return type is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax &&
            type.Modifiers.Any(SyntaxKind.PublicKeyword) &&
            type.Ancestors().OfType<BaseTypeDeclarationSyntax>().All(outer => outer.Modifiers.Any(SyntaxKind.PublicKeyword));
    }

    private static ILookup<string, TestKind> ReadTestNames(
        ISourceTree tree,
        List<string> paths,
        HashSet<string> moduleNames,
        Dictionary<string, List<FeatureEntry>> features,
        SourceConstants constants,
        List<ParsedFile> files)
    {
        var owners = features
            .SelectMany(module => module.Value.Select(feature => (feature.Id, Module: module.Key)))
            .GroupBy(feature => feature.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Module, StringComparer.Ordinal);

        // An ID that a package holds, such as one of CrestApps.Core, can't be read here and stays the name of its constant.
        var references = constants.FindReferences(owners.Keys.ToHashSet(StringComparer.Ordinal))
            .Select(reference => (reference.Reference, Module: owners[reference.Value]))
            .Concat(owners.Select(owner => (Reference: owner.Key, Module: owner.Value)))
            .ToLookup(reference => reference.Reference, reference => reference.Module, StringComparer.Ordinal);

        // A module's Abstractions and Core libraries often use the module's namespace, so the name alone doesn't tell them apart.
        var namespaces = files
            .SelectMany(file => file.Root.DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
                .OfType<BaseNamespaceDeclarationSyntax>()
                .Select(scope => (Name: scope.Name.ToString(), IsModule: moduleNames.Contains(file.Project))))
            .Distinct()
            .ToLookup(scope => scope.IsModule, scope => scope.Name);
        var moduleNamespaces = namespaces[true].ToHashSet(StringComparer.Ordinal);
        var allNamespaces = namespaces[false].Concat(moduleNamespaces).ToHashSet(StringComparer.Ordinal);

        // A test project often begins with the name of a module, so its own name must win over the module's.
        var sources = paths.Where(path => path.StartsWith("src/", StringComparison.Ordinal)).Select(path => path.Split('/')).Where(parts => parts.Length > 3).Select(parts => parts[2]).ToHashSet(StringComparer.Ordinal);
        var libraries = sources.Where(project => ModuleNames.Owner(project, moduleNames) is null).ToHashSet(StringComparer.Ordinal);
        var projects = paths.Select(path => path.Split('/'))
            .Where(parts => parts[0] == "tests" && parts.Length > 2)
            .Select(parts => parts[1])
            .Concat(sources)
            .ToHashSet(StringComparer.Ordinal);

        return tree.Read(paths.Where(path => path.StartsWith("tests/", StringComparison.Ordinal) && TestProjectKinds.Find(path.Split('/')[1]) is not null))
            .AsParallel()
            .SelectMany(file =>
            {
                var kind = TestProjectKinds.Find(file.Path.Split('/')[1]).Value;
                var named = QualifiedName().Matches(file.Text)
                    .Select(match => (Name: match.Groups["name"].Value, IsNamespace: match.Groups["scope"].Success))
                    .Distinct()
                    .SelectMany(match => Named(match.Name, match.IsNamespace));

                return named.Distinct(StringComparer.Ordinal).Select(module => (module, kind)).ToList();
            })
            .ToLookup(pair => pair.module, pair => pair.kind, StringComparer.Ordinal);

        IEnumerable<string> Named(
            string name,
            bool isNamespace)
        {
            // A feature ID may begin with the name of another module than the one that declares it, so the whole ID is tried first.
            // After "using" the same text is a namespace, whoever declares it.
            var project = !isNamespace && owners.ContainsKey(name)
                ? null
                : ModuleNames.LongestPrefix(name, projects);

            if (project is not null && moduleNames.Contains(project) && !IsOnlyInLibraries(name, project))
            {
                return [project];
            }

            var declared = isNamespace
                ? []
                : ModuleNames.Tails(name).SelectMany(tail => references[tail]);

            return project is not null && libraries.Contains(project)
                ? declared.Append(project)
                : declared;
        }

        // A shorter namespace than the module's name, such as "CrestApps.OrchardCore", says nothing about the module.
        bool IsOnlyInLibraries(string name, string module) => ModuleNames.LongestPrefix(name, allNamespaces) is { } scope && scope.Length >= module.Length && !moduleNamespaces.Contains(scope);
    }

    private static List<string> Sorted(IEnumerable<string> names)
    {
        return [.. names.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    [GeneratedRegex(@"(?<scope>\b(using|namespace)\s+)?(?<name>[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)+)", RegexOptions.ExplicitCapture)]
    private static partial Regex QualifiedName();

    private sealed record ParsedFile(string Path, CompilationUnitSyntax Root)
    {
        public string Project { get; } = Path.Split('/') is { Length: > 3 } parts
            ? parts[2]
            : string.Empty;

        public bool IsManifest => Path.Split('/') is { Length: 4 } parts && parts[3] == ManifestFile;
    }
}
