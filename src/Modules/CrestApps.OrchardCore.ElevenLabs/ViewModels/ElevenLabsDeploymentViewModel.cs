using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.ElevenLabs.ViewModels;

public class ElevenLabsDeploymentViewModel
{
    public string Endpoint { get; set; }

    public SecretInputViewModel ApiKey { get; set; }

    [BindNever]
    public bool HasApiKey { get; set; }
}
