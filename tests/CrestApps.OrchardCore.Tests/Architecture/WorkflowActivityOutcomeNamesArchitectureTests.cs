using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Guards that every outcome a workflow activity returns has exactly the name it declares, letter case included.
/// </summary>
/// <remarks>
/// <para>
/// A saved workflow stores the declared name in <c>Transition.SourceOutcomeName</c>, and Orchard Core follows a
/// transition only when that name equals the returned one. When the two differ, even only in casing, the branch never
/// runs and nothing is logged. The recipe schema of the activity lists the same names, so it is compared too.
/// </para>
/// <para>
/// Most modules are not referenced by this test project, so the guard reads the source. It follows an activity from
/// its execute and resume methods through the helpers of its own class and its base classes, and works out the names
/// passed to <c>Outcome(...)</c>. A returned name it cannot work out fails the test, unless the activity's outcomes
/// come from its settings.
/// </para>
/// </remarks>
public sealed partial class WorkflowActivityOutcomeNamesArchitectureTests
{
    private static readonly string[] _activityRoots = ["TaskActivity", "EventActivity", "Activity"];

    private static readonly string[] _entryMethods = ["Execute", "ExecuteAsync", "Resume", "ResumeAsync"];

    private static readonly string[] _declaringMethods = ["GetPossibleOutcomes", "GetPossibleOutcomesAsync"];

    // They declare "Drew blank" and return "Drew Blank". Remove them from here once
    // https://github.com/CrestApps/CrestApps.OrchardCore/pull/1644, which restores the declared name, is merged.
    private static readonly HashSet<string> _fixedByAnotherChange = new(StringComparer.Ordinal)
    {
        "AICompletionFromProfileTask",
        "AICompletionWithConfigTask",
    };

    // Returns the name of an ApprovalStatus value, which cannot be read from the activity's source.
    private static readonly HashSet<string> _returnsEnumNames = new(StringComparer.Ordinal)
    {
        "GetApprovalRequestTask",
    };

    // The base class returns Failed when the ticket is missing, and this task does not need a ticket (NeedsTicket).
    private static readonly HashSet<(string Activity, string Outcome)> _neverReturned =
    [
        ("FindTicketsTask", "Failed"),
    ];

    private static readonly Lazy<SourceModel> _model = new(SourceModel.Load);

    [Fact]
    public void EveryReturnedOutcome_IsDeclaredWithTheSameName()
    {
        var problems = new List<string>();
        var returnedCount = 0;

        foreach (var activity in _model.Value.GetActivities())
        {
            var declared = activity.ReadDeclaredOutcomes();
            var returned = activity.ReadReturnedOutcomes();
            returnedCount += returned.Names.Count;

            if (_fixedByAnotherChange.Contains(activity.Name))
            {
                continue;
            }

            var undeclared = returned.Names
                .Except(declared.Names, StringComparer.Ordinal)
                .Where(name => !_neverReturned.Contains((activity.Name, name)))
                .ToArray();

            if (undeclared.Length > 0)
            {
                problems.Add($"{activity.Name} returns {Quote(undeclared)} but declares {Quote(declared.Names)} ({activity.File})");
            }

            // Outcomes that come from the activity's settings cannot be compared by reading the source.
            if (returned.Unreadable.Count > 0 && declared.Unreadable.Count == 0 && !_returnsEnumNames.Contains(activity.Name))
            {
                problems.Add($"{activity.Name} returns an outcome this test cannot read: {string.Join(", ", returned.Unreadable)} ({activity.File})");
            }
        }

        // Guards the scan itself.
        Assert.True(returnedCount > 250, $"Only {returnedCount} returned outcomes were found, so the scan is broken.");
        Assert.True(problems.Count == 0, "A branch connected to these outcomes never runs, because the names differ:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void EveryActivitySchema_ListsTheDeclaredOutcomes()
    {
        var schemas = _model.Value.GetActivitySchemas();
        var problems = new List<string>();
        var compared = 0;

        foreach (var activity in _model.Value.GetActivities())
        {
            // RecipeSchemaCoverageArchitectureTests reports an activity without a schema.
            if (_fixedByAnotherChange.Contains(activity.Name) || !schemas.TryGetValue(activity.Name, out var schema))
            {
                continue;
            }

            var declared = activity.ReadDeclaredOutcomes().Names;
            var described = schema.ReadProperty("Outcomes");
            compared++;

            if (described.Unreadable.Count > 0 || !declared.SetEquals(described.Names))
            {
                problems.Add($"{activity.Name} declares {Quote(declared)} but its schema lists {Quote(described.Names)} ({schema.File})");
            }
        }

        // Guards the scan itself.
        Assert.True(compared > 200, $"Only {compared} activities were compared with their schema, so the scan is broken.");
        Assert.True(problems.Count == 0, "A recipe written from these schemas connects a branch to an outcome that does not exist:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    [GeneratedRegex(@"\bclass\s+(?<name>\w+)")]
    private static partial Regex ClassNameRegex();

    private static string Quote(IEnumerable<string> names)
        => string.Join(", ", names.Select(name => $"'{name}'"));

    private sealed class OutcomeNames
    {
        public HashSet<string> Names { get; } = new(StringComparer.Ordinal);

        public HashSet<string> Unreadable { get; } = new(StringComparer.Ordinal);
    }

    private sealed record ClassSource(string Name, string Owner, string Base, bool IsAbstract, string Project, string File, IReadOnlyList<MemberDeclarationSyntax> Members)
    {
        public ExpressionSyntax FindValue(string member)
        {
            foreach (var declaration in Members)
            {
                if (declaration is FieldDeclarationSyntax field)
                {
                    var variable = field.Declaration.Variables.FirstOrDefault(candidate => candidate.Identifier.ValueText == member);

                    if (variable?.Initializer is not null)
                    {
                        return variable.Initializer.Value;
                    }
                }
                else if (declaration is PropertyDeclarationSyntax property && property.Identifier.ValueText == member)
                {
                    return property.ExpressionBody?.Expression
                        ?? property.Initializer?.Value
                        ?? property.AccessorList?.Accessors.FirstOrDefault(accessor => accessor.ExpressionBody is not null)?.ExpressionBody.Expression;
                }
            }

            return null;
        }
    }

    private sealed class SourceModel
    {
        private readonly List<ClassSource> _classes = [];
        private readonly Dictionary<string, HashSet<string>> _unparsedFiles = new(StringComparer.Ordinal);
        private readonly HashSet<string> _parsedLater = new(StringComparer.Ordinal);
        private string _sourceRoot;
        private ILookup<string, ClassSource> _byName;

        public static SourceModel Load()
        {
            var sourceRoot = Path.Combine(FindRepositoryRoot(), "src");
            var model = new SourceModel { _sourceRoot = sourceRoot };

            var paths = SourceTreeFiles.Enumerate(sourceRoot, "*.cs", directory => SourceTreeFiles.IsBuildOutputDirectory(directory) || Path.GetFileName(directory) == "node_modules");

            // Opening thousands of files one after another is what takes the time, so they are read side by side.
            var sources = paths
                .AsParallel()
                .AsOrdered()
                .WithDegreeOfParallelism(Math.Min(8, Environment.ProcessorCount))
                .Select(path => ReadSource(sourceRoot, path));

            foreach (var (file, root, classNames) in sources)
            {
                if (root is not null)
                {
                    model.AddClasses(file, root);

                    continue;
                }

                foreach (var name in classNames)
                {
                    if (!model._unparsedFiles.TryGetValue(name, out var files))
                    {
                        model._unparsedFiles[name] = files = new HashSet<string>(StringComparer.Ordinal);
                    }

                    files.Add(file);
                }
            }

            model.IndexByName();

            return model;
        }

        public ClassReader[] GetActivities()
            => [.. GetReaders().Where(reader => _activityRoots.Contains(reader.RootBase, StringComparer.Ordinal))];

        public Dictionary<string, ClassReader> GetActivitySchemas()
            => GetReaders()
                .Where(reader => reader.DerivesFrom("WorkflowActivitySchemaDefinitionBase"))
                .ToDictionary(reader => reader.Name, StringComparer.Ordinal);

        // Finds a constant such as OrdersConstants.Events.Created.
        public ExpressionSyntax FindConstant(MemberAccessExpressionSyntax access, ClassSource from, out ClassSource declaring)
        {
            var member = access.Name.Identifier.ValueText;
            var (owner, outer) = access.Expression switch
            {
                IdentifierNameSyntax identifier => (identifier.Identifier.ValueText, null),
                MemberAccessExpressionSyntax nested => (nested.Name.Identifier.ValueText, (nested.Expression as IdentifierNameSyntax)?.Identifier.ValueText),
                _ => (null, null),
            };

            declaring = null;

            if (owner is null)
            {
                return null;
            }

            var candidates = FindConstantOwners(owner, outer, member);

            if (candidates.Length == 0 && _unparsedFiles.Remove(owner, out var files))
            {
                foreach (var file in files.Where(_parsedLater.Add))
                {
                    AddClasses(file, Parse(File.ReadAllText(Path.Combine(_sourceRoot, file))));
                }

                IndexByName();
                candidates = FindConstantOwners(owner, outer, member);
            }

            declaring = candidates.FirstOrDefault(candidate => candidate.Project == from.Project) ?? (candidates.Length == 1 ? candidates[0] : null);

            return declaring?.FindValue(member);
        }

        // An array, because working out a name can parse more files and so add classes.
        private ClassReader[] GetReaders()
            => [.. _classes.Where(candidate => !candidate.IsAbstract).Select(candidate => new ClassReader(this, GetChain(candidate)))];

        // Finds the class of a static helper such as SurveyStatusTask.ChangeAsync(...).
        public ClassSource FindHelper(string name, ClassSource from)
            => _byName[name].FirstOrDefault(candidate => candidate.Project == from.Project);

        private ClassSource[] FindConstantOwners(string owner, string outer, string member)
            => _byName[owner]
                .Where(candidate => (outer is null || candidate.Owner is null || candidate.Owner == outer) && candidate.FindValue(member) is not null)
                .ToArray();

        private List<ClassSource> GetChain(ClassSource declaration)
        {
            var chain = new List<ClassSource>();

            for (var current = declaration; current is not null && !chain.Contains(current);)
            {
                chain.Add(current);

                var name = current.Base;
                current = name is null
                    ? null
                    : _byName[name].FirstOrDefault(candidate => candidate.Project == current.Project) ?? _byName[name].FirstOrDefault();
            }

            return chain;
        }

        // Everything about activities uses a Workflows namespace. Another file is parsed only when a constant of one of
        // its classes is needed.
        private static (string File, SyntaxNode Root, string[] ClassNames) ReadSource(string sourceRoot, string path)
        {
            var file = Path.GetRelativePath(sourceRoot, path).Replace('\\', '/');
            var text = File.ReadAllText(path);

            return text.Contains("Workflows", StringComparison.Ordinal)
                ? (file, Parse(text), [])
                : (file, null, [.. ClassNameRegex().Matches(text).Select(match => match.Groups["name"].Value)]);
        }

        private static SyntaxNode Parse(string text)
            => CSharpSyntaxTree.ParseText(text, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken);

        private void AddClasses(string file, SyntaxNode root)
        {
            var segments = file.Split('/');
            var project = segments.Length > 1 ? segments[1] : segments[0];

            foreach (var declaration in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                var name = declaration.Identifier.ValueText;
                var owner = (declaration.Parent as ClassDeclarationSyntax)?.Identifier.ValueText;
                var baseName = GetSimpleName(declaration.BaseList?.Types.FirstOrDefault()?.Type);
                var isAbstract = declaration.Modifiers.Any(SyntaxKind.AbstractKeyword) || declaration.Modifiers.Any(SyntaxKind.StaticKeyword);
                var partIndex = declaration.Modifiers.Any(SyntaxKind.PartialKeyword)
                    ? _classes.FindIndex(candidate => candidate.Name == name && candidate.Owner == owner && candidate.Project == project)
                    : -1;

                if (partIndex < 0)
                {
                    _classes.Add(new ClassSource(name, owner, baseName, isAbstract, project, file, declaration.Members));

                    continue;
                }

                var part = _classes[partIndex];
                _classes[partIndex] = part with
                {
                    Base = part.Base ?? baseName,
                    IsAbstract = part.IsAbstract || isAbstract,
                    Members = [.. part.Members, .. declaration.Members],
                };
            }
        }

        private void IndexByName()
            => _byName = _classes.ToLookup(candidate => candidate.Name, StringComparer.Ordinal);

        private static string GetSimpleName(TypeSyntax type)
            => type switch
            {
                QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
                AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
                SimpleNameSyntax simple => simple.Identifier.ValueText,
                _ => null,
            };

        private static string FindRepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);

            while (directory is not null)
            {
                if (Directory.Exists(Path.Combine(directory.FullName, "src"))
                    && Directory.Exists(Path.Combine(directory.FullName, "tests", "CrestApps.OrchardCore.Tests")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException("Unable to locate the repository root from the test assembly location.");
        }
    }

    /// <summary>
    /// Reads the string values of a class together with the base classes it inherits from.
    /// </summary>
    private sealed class ClassReader
    {
        private readonly SourceModel _model;
        private readonly List<ClassSource> _chain;
        private readonly HashSet<MethodDeclarationSyntax> _reachable = [];

        public ClassReader(SourceModel model, List<ClassSource> chain)
        {
            _model = model;
            _chain = chain;
        }

        public string File => _chain[0].File;

        public string RootBase => _chain[^1].Base;

        public string Name
        {
            get
            {
                // An activity that does not override its name is named after its class.
                var overridden = ReadProperty("Name").Names;

                return overridden.Count == 1 ? overridden.Single() : _chain[0].Name;
            }
        }

        public bool DerivesFrom(string name)
            => _chain.Any(candidate => candidate.Name == name);

        public OutcomeNames ReadProperty(string property)
        {
            var result = new OutcomeNames();
            var value = FindMember(property);

            if (value is not null)
            {
                Read(value, null, result, []);
            }

            return result;
        }

        public OutcomeNames ReadDeclaredOutcomes()
        {
            var result = new OutcomeNames();

            foreach (var method in _declaringMethods.SelectMany(FindMethods))
            {
                foreach (var node in method.DescendantNodes())
                {
                    if (node is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [var name, ..] })
                    {
                        // new LocalizedString(...) is the argument of an outcome, not an outcome.
                        if (node is not ObjectCreationExpressionSyntax { Type: var type } || type.ToString() == "Outcome")
                        {
                            Read(name.Expression, method, result, []);
                        }
                    }
                    else if (node is InvocationExpressionSyntax invocation && IsOutcomeCall(invocation))
                    {
                        ReadAll(invocation.ArgumentList.Arguments.Select(argument => argument.Expression), method, result, []);
                    }
                }
            }

            return result;
        }

        public OutcomeNames ReadReturnedOutcomes()
        {
            var result = new OutcomeNames();
            var pending = new Queue<MethodDeclarationSyntax>(_entryMethods.SelectMany(FindMethods));

            while (pending.TryDequeue(out var method))
            {
                if (!_reachable.Add(method))
                {
                    continue;
                }

                foreach (var called in GetInvocations(method).Select(GetOwnMethodName).Where(name => name is not null && !_declaringMethods.Contains(name)))
                {
                    foreach (var target in FindMethods(called))
                    {
                        pending.Enqueue(target);
                    }
                }
            }

            foreach (var method in _reachable)
            {
                foreach (var invocation in GetInvocations(method).Where(IsOutcomeCall))
                {
                    ReadAll(invocation.ArgumentList.Arguments.Select(argument => argument.Expression), method, result, []);
                }
            }

            return result;
        }

        private static IEnumerable<InvocationExpressionSyntax> GetInvocations(SyntaxNode node)
            => node.DescendantNodes().OfType<InvocationExpressionSyntax>();

        // Outcome(...) and Outcomes(...) of the activity, and the WorkflowOutcomeResults.From(...) helper.
        private static bool IsOutcomeCall(InvocationExpressionSyntax invocation)
            => GetOwnMethodName(invocation) is "Outcome" or "Outcomes"
                || invocation.Expression.ToString() == "WorkflowOutcomeResults.From";

        private static string GetOwnMethodName(InvocationExpressionSyntax invocation)
            => invocation.Expression switch
            {
                SimpleNameSyntax simple => simple.Identifier.ValueText,
                MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax or BaseExpressionSyntax } access => access.Name.Identifier.ValueText,
                _ => null,
            };

        private ExpressionSyntax FindMember(string name)
            => _chain.Select(candidate => candidate.FindValue(name)).FirstOrDefault(value => value is not null);

        // The nearest implementation of every overload. Overloads are told apart by their number of parameters.
        private IEnumerable<MethodDeclarationSyntax> FindMethods(string name)
            => _chain
                .SelectMany(candidate => candidate.Members.OfType<MethodDeclarationSyntax>())
                .Where(method => method.Identifier.ValueText == name && (method.Body is not null || method.ExpressionBody is not null))
                .DistinctBy(method => method.ParameterList.Parameters.Count);

        private void ReadAll(IEnumerable<ExpressionSyntax> expressions, MethodDeclarationSyntax method, OutcomeNames result, HashSet<SyntaxNode> visited)
        {
            foreach (var expression in expressions)
            {
                Read(expression, method, result, visited);
            }
        }

        private void Read(ExpressionSyntax expression, MethodDeclarationSyntax method, OutcomeNames result, HashSet<SyntaxNode> visited)
        {
            if (!visited.Add(expression))
            {
                return;
            }

            switch (expression)
            {
                case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
                    result.Names.Add(literal.Token.ValueText);

                    break;

                case ThrowExpressionSyntax:
                    break;

                case ParenthesizedExpressionSyntax parenthesized:
                    Read(parenthesized.Expression, method, result, visited);

                    break;

                case AwaitExpressionSyntax awaited:
                    Read(awaited.Expression, method, result, visited);

                    break;

                case ConditionalExpressionSyntax conditional:
                    // A shared helper may return an outcome only when the activity declares it.
                    if (!GetInvocations(conditional.Condition).Any(invocation => _declaringMethods.Contains(GetOwnMethodName(invocation))))
                    {
                        Read(conditional.WhenTrue, method, result, visited);
                    }

                    Read(conditional.WhenFalse, method, result, visited);

                    break;

                case SwitchExpressionSyntax switched:
                    ReadAll(switched.Arms.Select(arm => arm.Expression), method, result, visited);

                    break;

                case CollectionExpressionSyntax collection when collection.Elements.All(element => element is ExpressionElementSyntax):
                    ReadAll(collection.Elements.Cast<ExpressionElementSyntax>().Select(element => element.Expression), method, result, visited);

                    break;

                // S["Done"]: an outcome made from a localized string is named after its key.
                case ElementAccessExpressionSyntax { ArgumentList.Arguments: [{ Expression: LiteralExpressionSyntax key }] } when key.IsKind(SyntaxKind.StringLiteralExpression):
                    result.Names.Add(key.Token.ValueText);

                    break;

                case InvocationExpressionSyntax invocation:
                    ReadInvocation(invocation, method, result, visited);

                    break;

                case IdentifierNameSyntax identifier:
                    ReadIdentifier(identifier, method, result, visited);

                    break;

                case MemberAccessExpressionSyntax access when _model.FindConstant(access, _chain[0], out var declaring) is { } constant:
                    new ClassReader(_model, [declaring]).Read(constant, null, result, visited);

                    break;

                default:
                    result.Unreadable.Add(expression.ToString());

                    break;
            }
        }

        private void ReadInvocation(InvocationExpressionSyntax invocation, MethodDeclarationSyntax method, OutcomeNames result, HashSet<SyntaxNode> visited)
        {
            var called = invocation.Expression.ToString();

            if (called == "nameof")
            {
                result.Names.Add(invocation.ArgumentList.Arguments[0].Expression.ToString().Split('.')[^1]);

                return;
            }

            if (called is "Task.FromResult" or "ValueTask.FromResult")
            {
                Read(invocation.ArgumentList.Arguments[0].Expression, method, result, visited);

                return;
            }

            var reader = this;
            var name = GetOwnMethodName(invocation);

            if (invocation.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax owner } access && _model.FindHelper(owner.Identifier.ValueText, _chain[0]) is { } helper)
            {
                reader = new ClassReader(_model, [helper]);
                name = access.Name.Identifier.ValueText;
            }

            var targets = name is null
                ? []
                : reader.FindMethods(name).Where(target => target.ParameterList.Parameters.Count == invocation.ArgumentList.Arguments.Count).ToArray();

            if (targets.Length == 0)
            {
                result.Unreadable.Add(invocation.ToString());

                return;
            }

            foreach (var target in targets)
            {
                var returned = target.ExpressionBody is not null
                    ? [target.ExpressionBody.Expression]
                    : target.Body.DescendantNodes(node => node is not AnonymousFunctionExpressionSyntax and not LocalFunctionStatementSyntax)
                        .OfType<ReturnStatementSyntax>()
                        .Select(statement => statement.Expression);

                reader.ReadAll(returned, target, result, visited);
            }
        }

        private void ReadIdentifier(IdentifierNameSyntax identifier, MethodDeclarationSyntax method, OutcomeNames result, HashSet<SyntaxNode> visited)
        {
            var name = identifier.Identifier.ValueText;

            // names.Select(name => new Outcome(name)): the parameter stands for each of the names.
            var lambda = identifier.Ancestors().OfType<SimpleLambdaExpressionSyntax>().FirstOrDefault(candidate => candidate.Parameter.Identifier.ValueText == name);

            if (lambda?.Parent?.Parent?.Parent is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Select" } select })
            {
                Read(select.Expression, method, result, visited);

                return;
            }

            if (method is not null)
            {
                var assigned = method.DescendantNodes().OfType<VariableDeclaratorSyntax>()
                    .Where(variable => variable.Identifier.ValueText == name && variable.Initializer is not null)
                    .Select(variable => variable.Initializer.Value)
                    .Concat(method.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                        .Where(assignment => assignment.Left is IdentifierNameSyntax left && left.Identifier.ValueText == name)
                        .Select(assignment => assignment.Right))
                    .ToArray();

                if (assigned.Length > 0)
                {
                    ReadAll(assigned, method, result, visited);

                    return;
                }

                var position = method.ParameterList.Parameters.IndexOf(parameter => parameter.Identifier.ValueText == name);

                if (position >= 0)
                {
                    ReadArguments(method, position, name, result, visited);

                    return;
                }
            }

            if (FindMember(name) is { } value)
            {
                Read(value, null, result, visited);

                return;
            }

            result.Unreadable.Add(name);
        }

        // A helper such as Finish(string outcome): the outcomes are what its callers pass.
        private void ReadArguments(MethodDeclarationSyntax method, int position, string parameterName, OutcomeNames result, HashSet<SyntaxNode> visited)
        {
            var found = false;

            foreach (var caller in _reachable)
            {
                foreach (var invocation in GetInvocations(caller).Where(invocation => GetOwnMethodName(invocation) == method.Identifier.ValueText))
                {
                    var arguments = invocation.ArgumentList.Arguments;
                    var argument = arguments.FirstOrDefault(candidate => candidate.NameColon?.Name.Identifier.ValueText == parameterName)
                        ?? arguments.ElementAtOrDefault(position);

                    if (argument is not null)
                    {
                        found = true;
                        Read(argument.Expression, caller, result, visited);
                    }
                }
            }

            if (!found)
            {
                result.Unreadable.Add(parameterName);
            }
        }
    }
}
