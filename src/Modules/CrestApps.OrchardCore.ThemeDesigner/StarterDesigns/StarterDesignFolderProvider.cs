using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// Reads the designs in the folders of modules (<see cref="ThemeStarterDesignOptions"/>). The files are part of the module,
/// so they are read once.
/// </summary>
internal sealed class StarterDesignFolderProvider : IThemeStarterDesignProvider
{
    private const string SharedFolder = "Shared";

    private const string ManifestFile = "design.json";

    private static readonly JsonSerializerOptions _serializerOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly ThemeStarterDesignOptions _options;
    private readonly IFileProvider _files;
    private readonly ILogger _logger;
    private readonly Lazy<Task<IReadOnlyList<ThemeStarterDesign>>> _designs;

    internal readonly IStringLocalizer S;

    public StarterDesignFolderProvider(
        IOptions<ThemeStarterDesignOptions> options,
        IHostEnvironment environment,
        ILogger<StarterDesignFolderProvider> logger,
        IStringLocalizer<StarterDesignFolderProvider> stringLocalizer)
    {
        _options = options.Value;
        _files = environment.ContentRootFileProvider;
        _logger = logger;
        _designs = new(ReadAsync);
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ThemeStarterDesign>> GetDesignsAsync(CancellationToken cancellationToken = default)
        => _designs.Value;

    private async Task<IReadOnlyList<ThemeStarterDesign>> ReadAsync()
    {
        var designs = new List<ThemeStarterDesign>();

        foreach (var folder in _options.Folders)
        {
            DesignFolder shared;

            try
            {
                shared = await ReadFolderAsync($"{folder}/{SharedFolder}");
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "What the starter designs in '{Folder}' share can't be read, so there are none of them.", folder);

                continue;
            }

            foreach (var entry in _files.GetDirectoryContents(folder).Where(entry => entry.IsDirectory && entry.Name != SharedFolder).OrderBy(entry => entry.Name, StringComparer.Ordinal))
            {
                try
                {
                    if (await ReadFolderAsync($"{folder}/{entry.Name}") is { Design: not null } own)
                    {
                        var design = Combine(own, shared);

                        Check(design);
                        designs.Add(design);
                    }
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException)
                {
                    _logger.LogError(ex, "The starter design in '{Folder}' can't be read.", $"{folder}/{entry.Name}");
                }
            }
        }

        return designs;
    }

    // A file that asks for a value the design doesn't have is found here, and not by the person who chooses the design.
    private void Check(ThemeStarterDesign design)
    {
        const string type = "Page";

        var values = StarterDesignValues.Create(
            design,
            new Dictionary<string, string>(),
            design.MaxSections > 0 ? [new ThemeStarterDesignSection { ContentType = type }] : [],
            new Dictionary<string, string> { [type] = type },
            S);

        if (values.Errors.Count > 0)
        {
            throw new InvalidOperationException(string.Join(' ', values.Errors.Select(error => error.Message)));
        }

        foreach (var source in design.Templates.Values)
        {
            values.Render(source, isStylesheet: false);
        }

        foreach (var source in design.Stylesheets.Values)
        {
            values.Render(source, isStylesheet: true);
        }
    }

    private static ThemeStarterDesign Combine(DesignFolder own, DesignFolder shared)
    {
        var design = own.Design;

        // The parameters of the design are in the place of the shared ones they take over.
        design.Parameters =
        [
            .. (shared.Design?.Parameters ?? []).Select(parameter => design.Parameters.Find(other => other.Name == parameter.Name) ?? parameter),
            .. design.Parameters.Where(parameter => shared.Design?.Parameters.Exists(other => other.Name == parameter.Name) != true),
        ];

        foreach (var (name, content) in shared.Templates.Concat(own.Templates))
        {
            design.Templates[name] = content;
        }

        // What every design needs comes first, so the design's own rules win.
        var css = shared.Stylesheets.Where(file => !own.Stylesheets.ContainsKey(file.Key)).Concat(own.Stylesheets).Select(file => file.Value.Trim()).ToArray();

        if (css.Length > 0)
        {
            design.Stylesheets[StarterDesignConstants.StylesheetName] = string.Join("\n\n", css) + "\n";
        }

        return design;
    }

    private async Task<DesignFolder> ReadFolderAsync(string path)
    {
        var folder = new DesignFolder();

        foreach (var file in _files.GetDirectoryContents(path).Where(file => !file.IsDirectory).OrderBy(file => file.Name, StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(file.Name);

            switch (Path.GetExtension(file.Name))
            {
                case ".liquid":
                    folder.Templates[name] = await ReadFileAsync(file);

                    break;
                case ".css":
                    folder.Stylesheets[name] = await ReadFileAsync(file);

                    break;
                case ".json" when file.Name == ManifestFile:
                    folder.Design = JsonSerializer.Deserialize<ThemeStarterDesign>(await ReadFileAsync(file), _serializerOptions);

                    break;
            }
        }

        return folder;
    }

    private static async Task<string> ReadFileAsync(IFileInfo file)
    {
        await using var stream = file.CreateReadStream();
        using var reader = new StreamReader(stream);

        return (await reader.ReadToEndAsync()).ReplaceLineEndings("\n");
    }

    private sealed class DesignFolder
    {
        public ThemeStarterDesign Design { get; set; }

        public Dictionary<string, string> Templates { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> Stylesheets { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
