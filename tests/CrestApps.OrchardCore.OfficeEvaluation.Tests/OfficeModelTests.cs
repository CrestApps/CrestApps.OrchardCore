using CrestApps.OrchardCore.OfficeEvaluation.Running;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

public sealed class OfficeModelTests : IDisposable
{
    private const string KeyVariable = "OFFICE_EVALUATION_TEST_KEY";
    private const string NameVariable = "OFFICE_EVALUATION_TEST_MODEL";

    private readonly string _path = Path.GetTempFileName();

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(KeyVariable, null);
        Environment.SetEnvironmentVariable(NameVariable, null);
        File.Delete(_path);
    }

    [Fact]
    public void Load_Variables_AreFilledIn_AndOnlyTheKeyIsSecret()
    {
        Environment.SetEnvironmentVariable(KeyVariable, "key \"1\"");
        Environment.SetEnvironmentVariable(NameVariable, "small");

        var model = Load("${env:" + KeyVariable + "}", "${setting:" + NameVariable + "|big}");

        Assert.Equal("small", model.Name);
        Assert.Equal("key \"1\"", model.Steps[0]["ApiKey"].GetValue<string>());
        Assert.Equal(["key \"1\""], model.Secrets);
        Assert.DoesNotContain("key", model.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_MissingVariable_HasItsDefault()
    {
        var model = Load("${env:" + KeyVariable + "|added-by-the-network}", "${setting:" + NameVariable + "|big}");

        Assert.Equal("big", model.Name);
        Assert.Equal("added-by-the-network", model.Steps[0]["ApiKey"].GetValue<string>());
        Assert.Empty(model.Secrets);
    }

    [Fact]
    public void Load_MissingVariableWithoutDefault_Throws()
        => Assert.Contains(KeyVariable, Assert.Throws<InvalidOperationException>(() => Load("${env:" + KeyVariable + "}", "big")).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("https://shop.openai.azure.com", "https://shop.openai.azure.com/openai/v1")]
    [InlineData("https://shop.openai.azure.com/openai/v1/", "https://shop.openai.azure.com/openai/v1")]
    [InlineData("https://shop.openai.azure.com/openai/deployments/a/chat/completions?api-version=2024-10-21", "https://shop.openai.azure.com/openai/v1")]
    [InlineData("https://shop.services.ai.azure.com/api/projects/a", "https://shop.services.ai.azure.com/openai/v1")]
    [InlineData("https://models.example.com/v1", "https://models.example.com/v1")]
    public void Load_Endpoint_IsWhereTheProviderSpeaksAsOpenAI_AndItsHostIsSecret(string value, string expected)
    {
        Environment.SetEnvironmentVariable(KeyVariable, value);

        var model = Load("${endpoint:" + KeyVariable + "}", "big");

        Assert.Equal(expected, model.Steps[0]["ApiKey"].GetValue<string>());
        Assert.Equal([new Uri(value).Host], model.Secrets);
    }

    [Fact]
    public void Load_EndpointThatIsNoAddress_Throws()
    {
        Environment.SetEnvironmentVariable(KeyVariable, "shop");

        Assert.Contains(KeyVariable, Assert.Throws<InvalidOperationException>(() => Load("${endpoint:" + KeyVariable + "}", "big")).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "big")]
    [InlineData("small", "small")]
    public void Load_DefaultCanBeAnotherVariable(string value, string expected)
    {
        Environment.SetEnvironmentVariable(NameVariable, value);

        Assert.Equal(expected, Load("key", "${setting:" + KeyVariable + "|${setting:" + NameVariable + "|big}}").Name);
    }

    [Fact]
    public void Load_SeveralModels_TakesTheOneThatIsNamed()
    {
        const string Models = """{ "name": "${setting:OFFICE_EVALUATION_TEST_MODEL|big}", "steps": [], "models": { "big": { "answersAs": [ "big-1" ], "inputPrice": 2, "cachedInputPrice": 1, "outputPrice": 8 } } }""";
        File.WriteAllText(_path, Models);

        var model = OfficeModel.Load(_path);

        Assert.Equal(("big-1", 2m, 1m, 8m), (Assert.Single(model.AnswersAs), model.InputPrice, model.CachedInputPrice, model.OutputPrice));

        Environment.SetEnvironmentVariable(NameVariable, "small");
        Assert.Contains("'small'. It knows big.", Assert.Throws<InvalidOperationException>(() => OfficeModel.Load(_path)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Cost_CountsCachedTokensOnce()
    {
        var model = new OfficeModel { Name = "a", Steps = [], InputPrice = 2m, CachedInputPrice = 0.5m, OutputPrice = 10m };

        Assert.Equal((0.6m * 2m) + (0.4m * 0.5m) + (0.1m * 10m), model.GetCost(new ModelCall("a", 1_000_000, 400_000, 100_000, 0)));
    }

    [Fact]
    public void ModelFiles_NeedNoKey_AndHavePricesAndIds()
    {
        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "office-models"), "*.json");

        Assert.NotEmpty(files);
        Assert.All(files, file =>
        {
            var model = OfficeModel.Load(file);

            Assert.True(model.InputPrice > 0m && model.CachedInputPrice > 0m && model.OutputPrice > 0m);
            Assert.NotEmpty(model.AnswersAs);
            Assert.NotEmpty(model.Hosts);
            Assert.NotEmpty(model.Steps);
        });
    }

    private OfficeModel Load(string key, string name)
    {
        File.WriteAllText(_path, $$"""{ "name": "{{name}}", "steps": [ { "ApiKey": "{{key}}" } ] }""");

        return OfficeModel.Load(_path);
    }
}
