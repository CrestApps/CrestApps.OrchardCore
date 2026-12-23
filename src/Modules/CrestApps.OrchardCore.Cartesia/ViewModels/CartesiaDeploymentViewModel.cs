using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Cartesia.ViewModels;

public class CartesiaDeploymentViewModel
{
    public string Endpoint { get; set; }

    public SecretInputViewModel ApiKey { get; set; }

    [BindNever]
    public bool HasApiKey { get; set; }
}
