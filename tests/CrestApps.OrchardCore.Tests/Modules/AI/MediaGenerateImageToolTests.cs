using CrestApps.Core.AI;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tools;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.AI.Tools;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.Tests.Modules.AI;

#pragma warning disable MEAI001 // Image generation in Microsoft.Extensions.AI is experimental.

/// <summary>
/// SEC-A16: CrestApps.Core's <c>generate_image</c> tool writes the provider's image address into the answer, which the
/// chat (it shows images only from the site and the hosts it lists) and the site's image policy refuse, and an image
/// returned as data went back to the model as text. With Orchard Core Media on, the tool keeps the image in the tenant's
/// media and the answer shows it from there.
/// </summary>
public sealed class MediaGenerateImageToolTests
{
    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Fact]
    public void MediaStartup_ReplacesThePackageToolUnderTheSameName()
    {
        var services = new ServiceCollection().AddOptions();
        services.AddCoreAITool<GenerateImageTool>(GenerateImageTool.TheName);

        new GeneratedImagesMediaStartup().ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        Assert.IsType<MediaGenerateImageTool>(provider.GetRequiredKeyedService<AITool>(GenerateImageTool.TheName));
        Assert.Equal(typeof(MediaGenerateImageTool), provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools[GenerateImageTool.TheName].ToolType);
    }

    [Fact]
    public async Task InvokeAsync_KeepsTheImageInTheTenantMedia_AndAnswersWithItsAddress()
    {
        var generator = new FakeImageGenerator(new DataContent(_png, "image/png"));
        var storedPaths = new List<string>();
        var mediaFileStore = new Mock<IMediaFileStore>();
        mediaFileStore
            .Setup(store => store.CreateFileFromStreamAsync(It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<bool>()))
            .ReturnsAsync((string path, Stream stream, bool overwrite) =>
            {
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                Assert.Equal(_png, buffer.ToArray());
                storedPaths.Add(path);

                return path;
            });
        mediaFileStore
            .Setup(store => store.MapPathToPublicUrl(It.IsAny<string>()))
            .Returns((string path) => "/media/" + path);

        var result = await InvokeAsync(generator, mediaFileStore.Object);

        var path = Assert.Single(storedPaths);
        Assert.StartsWith(MediaGenerateImageTool.MediaFolder + "/", path, StringComparison.Ordinal);
        Assert.EndsWith(".png", path, StringComparison.Ordinal);
        Assert.Equal($"![Generated Image](/media/{path})", result.Trim());
        Assert.DoesNotContain("data:", result, StringComparison.Ordinal);
        Assert.Equal(ImageGenerationResponseFormat.Data, generator.Options.ResponseFormat);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheProviderReturnsOnlyAnAddress_WritesTheAddress()
    {
        var generator = new FakeImageGenerator(new UriContent(new Uri("https://images.provider.example/abc.png"), "image/png"));
        var mediaFileStore = new Mock<IMediaFileStore>(MockBehavior.Strict);

        var result = await InvokeAsync(generator, mediaFileStore.Object);

        Assert.Equal("![Generated Image](https://images.provider.example/abc.png)", result.Trim());
    }

    [Fact]
    public async Task InvokeAsync_DoesNotKeepAFileThatIsNotAnImage()
    {
        var generator = new FakeImageGenerator(new DataContent(_png, "text/html"));
        var mediaFileStore = new Mock<IMediaFileStore>(MockBehavior.Strict);

        var result = await InvokeAsync(generator, mediaFileStore.Object);

        Assert.Equal("No images were generated.", result);
    }

    private static async Task<string> InvokeAsync(IImageGenerator generator, IMediaFileStore mediaFileStore)
    {
        var deployment = new AIDeployment { Name = "image-model", ClientName = "OpenAI" };
        var deploymentManager = new Mock<IAIDeploymentManager>();
        deploymentManager
            .Setup(manager => manager.ResolveSlotAsync(AIDeploymentSlotNames.Image, It.IsAny<string>(), "OpenAI", It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(deployment);

        var clientFactory = new Mock<IAIClientFactory>();
        clientFactory
            .Setup(factory => factory.CreateImageGeneratorAsync(deployment, It.IsAny<Action<ImageGeneratorBuilder>>()))
            .ReturnsAsync(generator);

        var services = new ServiceCollection()
            .AddSingleton(deploymentManager.Object)
            .AddSingleton(clientFactory.Object)
            .AddSingleton(mediaFileStore)
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .BuildServiceProvider();

        using var scope = AIInvocationScope.Begin(new AIInvocationContext
        {
            ToolExecutionContext = new AIToolExecutionContext(new object()) { ClientName = "OpenAI" },
        });

        var result = await new MediaGenerateImageTool().InvokeAsync(
            new AIFunctionArguments(new Dictionary<string, object> { ["prompt"] = "A lighthouse at dusk" }) { Services = services });

        return Assert.IsType<string>(result);
    }

    private sealed class FakeImageGenerator : IImageGenerator
    {
        private readonly AIContent _content;

        public FakeImageGenerator(AIContent content)
        {
            _content = content;
        }

        public ImageGenerationOptions Options { get; private set; }

        public Task<ImageGenerationResponse> GenerateAsync(ImageGenerationRequest request, ImageGenerationOptions options = null, CancellationToken cancellationToken = default)
        {
            Options = options;

            return Task.FromResult(new ImageGenerationResponse([_content]));
        }

        public object GetService(Type serviceType, object serviceKey = null)
            => null;

        public void Dispose()
        {
        }
    }
}

#pragma warning restore MEAI001
