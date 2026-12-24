using System.Reflection;
using System.Security.Claims;
using System.Text.RegularExpressions;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tests.Architecture;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Every AI tool reads its caller through <c>AIToolCallerPrincipal</c>: a phone or SMS channel publishes the customer as a visitor,
/// and a tool that fell back to the request's user when the published caller was not signed in acted as the staff member
/// whose request started the turn.
/// </summary>
public sealed partial class AIToolCallerUsageTests
{
    private static readonly ClaimsPrincipal _staff = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "staff"), new Claim(ClaimTypes.Name, "staff")], "Test"));

    // A tool that reads the request's user for a reason the shared caller does not cover, with the reason.
    private static readonly Dictionary<string, string> _allowed = new(StringComparer.Ordinal)
    {
        // Orchard's content handlers set the owner from the request's user; the tool only decides whether they will.
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Contents/CreateOrUpdateContentTool.cs"] = "content handlers read the request's user",
    };

    [Fact]
    public void ToolBases_GetCaller_IgnoreTheStaffRequest_WhenTheChannelPublishedAVisitor()
    {
        // Arrange
        var services = Services(new ClaimsPrincipal(new ClaimsIdentity()));
        var methods = GetCallerMethods();
        var wrong = new List<string>();

        // Act
        foreach (var method in methods)
        {
            if (method.Invoke(null, [services]) is not null)
            {
                wrong.Add(method.DeclaringType.FullName);
            }
        }

        // Assert
        Assert.True(methods.Count >= 15, $"Only {methods.Count} tool bases with GetCaller were found; the scan no longer matches the modules.");
        Assert.True(wrong.Count == 0, "These tool bases took the request's user over the visitor the channel published: " + string.Join(", ", wrong));
    }

    [Fact]
    public void ToolBases_GetCaller_AreTheRequestsUser_OnAnOrdinaryRequest()
    {
        // Arrange
        var services = Services(published: null);

        // Act
        var wrong = GetCallerMethods().Where(method => !ReferenceEquals(_staff, method.Invoke(null, [services]))).Select(method => method.DeclaringType.FullName).ToList();

        // Assert
        Assert.Empty(wrong);
    }

    [Fact]
    public void AITools_ReadTheCallerOnlyThroughAIToolCallerPrincipal()
    {
        // Arrange
        var repositoryRoot = ProjectReferenceRulesTests.FindRepositoryRoot();
        var offending = new List<string>();
        var scanned = 0;

        // Act
        foreach (var file in SourceTreeFiles.Enumerate(Path.Combine(repositoryRoot, "src"), "*.cs", directory => SourceTreeFiles.IsBuildOutputDirectory(directory) || Path.GetFileName(directory) == "node_modules"))
        {
            var relative = Path.GetRelativePath(repositoryRoot, file).Replace('\\', '/');
            var text = File.ReadAllText(file);

            // A tool's helpers (AIModuleTools, AIProfileToolSupport and the like) read the caller for it, so they are held
            // to the same rule.
            if ((!AIFunctionClass().IsMatch(text) && !ToolHelperFile().IsMatch(Path.GetFileName(file))) || _allowed.ContainsKey(relative))
            {
                continue;
            }

            scanned++;

            if (DirectCallerRead().Match(text) is { Success: true } match)
            {
                offending.Add($"{relative}:{text.AsSpan(0, match.Index).Count('\n') + 1}");
            }
        }

        // Assert
        Assert.True(scanned > 50, $"Only {scanned} AI tool files were scanned; the scan no longer matches the repository layout.");
        Assert.True(offending.Count == 0,
            "These AI tools read the caller from IUserAccessor or the request themselves. Use AIToolCallerPrincipal.Get or AIToolCallerPrincipal.GetSignedIn:"
            + Environment.NewLine + string.Join(Environment.NewLine, offending.Order(StringComparer.Ordinal).Select(entry => "    " + entry)));
    }

    private static List<MethodInfo> GetCallerMethods()
    {
        var methods = new List<MethodInfo>();

        foreach (var path in Directory.GetFiles(AppContext.BaseDirectory, "CrestApps.OrchardCore.*.dll"))
        {
            Type[] types;

            try
            {
                types = Assembly.Load(AssemblyName.GetAssemblyName(path)).GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = [.. ex.Types.Where(type => type is not null)];
            }

            foreach (var type in types.Where(type => type.IsClass && typeof(AIFunction).IsAssignableFrom(type)))
            {
                var method = type.GetMethod("GetCaller", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, [typeof(IServiceProvider)]);

                if (method is not null && method.ReturnType == typeof(ClaimsPrincipal))
                {
                    methods.Add(method);
                }
            }
        }

        return methods;
    }

    private static ServiceProvider Services(ClaimsPrincipal published)
    {
        var services = new ServiceCollection();
        var httpContextAccessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = _staff } };
        services.AddSingleton<IHttpContextAccessor>(httpContextAccessor);
        services.AddSingleton<IUserAccessor>(published is null ? new UserAccessor(httpContextAccessor) : new PublishedUserAccessor { User = published });

        return services.BuildServiceProvider();
    }

    private sealed class PublishedUserAccessor : IUserAccessor
    {
        public ClaimsPrincipal User { get; set; }
    }

    [GeneratedRegex(@":\s*AIFunction\b|class \w+ToolBase\b|:\s*\w+ToolBase\b")]
    private static partial Regex AIFunctionClass();

    [GeneratedRegex(@"Get(Required)?Service<IUserAccessor>\(\)\??\.User\b|_userAccessor\??\.User\b|HttpContext\??\.User\b")]
    private static partial Regex DirectCallerRead();

    [GeneratedRegex(@"(ToolSupport|ToolHelpers|ModuleTools|AgentTools|ToolResults)\.cs$")]
    private static partial Regex ToolHelperFile();
}
