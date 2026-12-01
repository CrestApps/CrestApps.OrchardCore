using CrestApps.Core;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Mcp.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Client;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// The local (stdio) MCP transport for Orchard Core. It starts the connection's command as a process on the server,
/// so it refuses to on any tenant other than the default one (a child tenant that had the feature enabled before it
/// became default-tenant-only keeps the feature but can't start anything), and only starts a command the host's
/// <see cref="McpStdioOptions.AllowedCommands"/> list allows when one is set.
/// </summary>
internal sealed class GuardedStdioClientTransportProvider : IMcpClientTransportProvider
{
    private readonly ShellSettings _shellSettings;
    private readonly McpStdioOptions _options;
    private readonly ILogger _logger;
    private readonly StdioClientTransportProvider _inner = new();

    // Environment variables that change which program runs or what it loads before its own code: with them a connection
    // could make an allowed command run something else. Whenever the host lists its allowed commands, a connection sets
    // only the variables the host lists too; these are allowed only when listed by their full name.
    private static readonly string[] _programChangingVariables =
    [
        "PATH", "PATHEXT", "COMSPEC", "SHELL", "BASH_ENV", "ENV",
        "NODE_OPTIONS", "NODE_PATH", "NPM_CONFIG_PREFIX", "NPM_CONFIG_REGISTRY", "NPM_CONFIG_USERCONFIG",
        "PYTHONPATH", "PYTHONHOME", "PYTHONSTARTUP", "PYTHONUSERBASE",
        "LD_PRELOAD", "LD_LIBRARY_PATH", "LD_AUDIT", "DYLD_INSERT_LIBRARIES", "DYLD_LIBRARY_PATH", "DYLD_FRAMEWORK_PATH",
        "PERL5OPT", "PERL5LIB", "RUBYOPT", "RUBYLIB", "JAVA_TOOL_OPTIONS", "_JAVA_OPTIONS", "DOTNET_STARTUP_HOOKS",
        "UV_INDEX_URL", "UV_EXTRA_INDEX_URL", "PIP_INDEX_URL", "PIP_EXTRA_INDEX_URL", "DOCKER_HOST",
    ];

    // The extensions Windows runs a bare name with, in the default PATHEXT order. A name with another extension is a
    // different program, so it must be allowed as it is.
    private static readonly string[] _executableExtensions = [".com", ".exe", ".bat", ".cmd"];

    // What cmd.exe appends to a bare name when PATHEXT is not set: Windows' own default list. The shadow check uses it
    // together with the host's and the connection's PATHEXT, as cmd.exe tries every listed extension in the working
    // directory (review 4: a .js or .vbs file started before the program on PATH).
    private const string DefaultPathExtensions = ".com;.exe;.bat;.cmd;.vbs;.vbe;.js;.jse;.wsf;.wsh;.msc;.cpl";

    /// <summary>
    /// Initializes a new instance of the <see cref="GuardedStdioClientTransportProvider"/> class.
    /// </summary>
    /// <param name="shellSettings">The settings of the current tenant.</param>
    /// <param name="options">The host's stdio settings.</param>
    /// <param name="logger">The logger.</param>
    public GuardedStdioClientTransportProvider(
        ShellSettings shellSettings,
        IOptions<McpStdioOptions> options,
        ILogger<GuardedStdioClientTransportProvider> logger)
    {
        _shellSettings = shellSettings;
        _options = options.Value;
        _logger = logger;
    }

    /// <inheritdoc/>
    public bool CanHandle(McpConnection connection)
        => connection?.Source == McpConstants.TransportTypes.StdIo;

    /// <inheritdoc/>
    public Task<IClientTransport> GetAsync(McpConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        if (!_shellSettings.IsDefaultShell())
        {
            _logger.LogWarning("The local MCP connection '{ConnectionId}' was not started: tenant '{Tenant}' is not the default tenant.", connection.ItemId, _shellSettings.Name);

            throw new InvalidOperationException("Local (stdio) MCP connections can only run on the default tenant.");
        }

        if (connection.TryGet<StdioMcpConnectionMetadata>(out var metadata) && !IsAllowed(metadata.Command, _options.AllowedCommands))
        {
            _logger.LogWarning("The local MCP connection '{ConnectionId}' was not started: its command is not in the host's allowed commands.", connection.ItemId);

            throw new InvalidOperationException("The command of this local (stdio) MCP connection is not one the host allows.");
        }

        if (_options.AllowedCommands.Length > 0 && FindRefusedVariable(metadata?.EnvironmentVariables, _options.AllowedEnvironmentVariables) is { } variable)
        {
            _logger.LogWarning("The local MCP connection '{ConnectionId}' was not started: it sets an environment variable the host does not allow.", connection.ItemId);

            throw new InvalidOperationException($"This local (stdio) MCP connection sets {variable}, which the host's allowed environment variables don't include.");
        }

        // On Windows the command runs through cmd.exe, which looks in the working directory before PATH: an allowed bare
        // name would start a file of that name the connection's working directory holds (review 3).
        if (_options.AllowedCommands.Length > 0 &&
            OperatingSystem.IsWindows() &&
            FindShadowingFile(metadata?.Command, metadata?.WorkingDirectory ?? Environment.CurrentDirectory, GetPathExtensions(metadata?.EnvironmentVariables)) is not null)
        {
            _logger.LogWarning("The local MCP connection '{ConnectionId}' was not started: its working directory holds a file its command would start.", connection.ItemId);

            throw new InvalidOperationException("The working directory of this local (stdio) MCP connection holds a file with its command's name, which would start instead of the program the host allows.");
        }

        return _inner.GetAsync(connection);
    }

    /// <summary>
    /// Whether a command may be started under the allowlist. An empty list allows any command. A bare command name, such
    /// as <c>npx</c> or <c>npx.cmd</c>, must be in the list as it is, or without an executable extension (<c>.exe</c>,
    /// <c>.cmd</c>, <c>.bat</c> or <c>.com</c>): with <c>["npx"]</c>, <c>npx.anything</c> is refused. A command given as a
    /// path, a drive-relative one such as <c>C:npx</c> included, is allowed only when that exact path is in the list: with
    /// <c>["npx"]</c>, <c>\\host\share\npx.exe</c> is refused. The list limits the program only; its arguments and working
    /// directory are not checked, so <c>npx -y</c> with any package name still runs that package. Environment variables
    /// that change which program runs are refused separately.
    /// </summary>
    /// <param name="command">The command to start.</param>
    /// <param name="allowedCommands">The commands the host allows.</param>
    internal static bool IsAllowed(string command, IReadOnlyCollection<string> allowedCommands)
    {
        if (allowedCommands is null || allowedCommands.Count == 0)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(command))
        {
            return false;
        }

        var trimmed = command.Trim();

        if (IsPath(trimmed))
        {
            return allowedCommands.Any(allowed => string.Equals(allowed?.Trim(), trimmed, StringComparison.OrdinalIgnoreCase));
        }

        var extension = Path.GetExtension(trimmed);
        var withoutExtension = _executableExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase)
            ? trimmed[..^extension.Length]
            : trimmed;

        return allowedCommands.Any(allowed =>
            string.Equals(allowed?.Trim(), trimmed, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(allowed?.Trim(), withoutExtension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Returns the file in a working directory that a bare command name would start before the program on <c>PATH</c>
    /// (<c>cmd.exe</c> looks in the working directory first), or <see langword="null"/>. A command given as a path starts
    /// that path, so it has none.
    /// </summary>
    /// <param name="command">The command to start.</param>
    /// <param name="workingDirectory">The directory the command starts in.</param>
    /// <param name="pathExtensions">
    /// The extensions <c>cmd.exe</c> may append to the name, such as <c>.exe</c> or <c>.js</c>. When
    /// <see langword="null"/>, Windows' default list and the host's <c>PATHEXT</c> are used.
    /// </param>
    internal static string FindShadowingFile(string command, string workingDirectory, IEnumerable<string> pathExtensions = null)
    {
        var trimmed = command?.Trim();

        if (string.IsNullOrEmpty(trimmed) || IsPath(trimmed) || string.IsNullOrWhiteSpace(workingDirectory))
        {
            return null;
        }

        // The name as it is and with each extension appended: a file of any of these names refuses the start.
        IEnumerable<string> candidates = [trimmed, .. (pathExtensions ?? GetPathExtensions(null)).Select(extension => trimmed + extension)];

        return candidates
            .Select(candidate => Path.Combine(workingDirectory, candidate))
            .FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// Returns every extension <c>cmd.exe</c> may append to a bare command name: Windows' default list, the host's
    /// <c>PATHEXT</c> and the <c>PATHEXT</c> the connection sets (when the host lets it), each starting with a dot.
    /// </summary>
    /// <param name="variables">The connection's environment variables.</param>
    internal static string[] GetPathExtensions(IReadOnlyDictionary<string, string> variables)
    {
        var connectionValue = variables?
            .FirstOrDefault(pair => string.Equals(pair.Key?.Trim(), "PATHEXT", StringComparison.OrdinalIgnoreCase))
            .Value;

        return $"{DefaultPathExtensions};{Environment.GetEnvironmentVariable("PATHEXT")};{connectionValue}"
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(extension => extension.StartsWith('.') ? extension : "." + extension)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    // A separator or a drive (C:npx) makes a command a path, which runs that file rather than one found on PATH.
    private static bool IsPath(string command)
        => command.IndexOfAny(['/', '\\', ':']) >= 0;

    /// <summary>
    /// Returns the first environment variable a connection sets that the host does not allow, or <see langword="null"/>.
    /// A list of names to refuse could never be complete (<c>CORECLR_PROFILER_PATH</c>, <c>HOME</c> for <c>.npmrc</c>,
    /// <c>GIT_SSH_COMMAND</c> and many more change what runs), so only the names the host lists are allowed.
    /// </summary>
    /// <param name="variables">The connection's environment variables.</param>
    /// <param name="allowedVariables">The variables the host allows: full names, or prefixes ending with <c>*</c>.</param>
    internal static string FindRefusedVariable(IReadOnlyDictionary<string, string> variables, IReadOnlyCollection<string> allowedVariables)
        => variables?.Keys.FirstOrDefault(name => !IsAllowedVariable(name?.Trim(), allowedVariables));

    private static bool IsAllowedVariable(string name, IReadOnlyCollection<string> allowedVariables)
    {
        // A name with "=" or a control character is not one name: the child process reads the part before "=" as the
        // name, so "NODE_OPTIONS=--require" would pass a NODE_* entry and set NODE_OPTIONS.
        if (string.IsNullOrEmpty(name) || allowedVariables is null || name.Any(character => character == '=' || char.IsControl(character)))
        {
            return false;
        }

        var changesProgram = _programChangingVariables.Contains(name, StringComparer.OrdinalIgnoreCase);

        foreach (var entry in allowedVariables)
        {
            var allowed = entry?.Trim();

            if (string.IsNullOrEmpty(allowed))
            {
                continue;
            }

            if (string.Equals(allowed, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!changesProgram &&
                allowed.EndsWith('*') &&
                name.StartsWith(allowed[..^1], StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
