using CrestApps.Core;
using CrestApps.Core.AI.Models;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Changes the credentials an AI data source keeps for the server it reads.
/// </summary>
public static class AIDataSourceSecrets
{
    /// <summary>
    /// Changes each credential of a data source.
    /// </summary>
    /// <param name="dataSource">The data source.</param>
    /// <param name="change">Gives the new value for a stored one.</param>
    public static void Change(AIDataSource dataSource, Func<string, string> change)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(change);

        if (dataSource.TryGet<AzureAISearchSourceMetadata>(out var azure))
        {
            azure.ApiKey = change(azure.ApiKey);
            dataSource.Put(azure);
        }

        if (dataSource.TryGet<ElasticsearchSourceMetadata>(out var elasticsearch))
        {
            elasticsearch.Password = change(elasticsearch.Password);
            elasticsearch.ApiKey = change(elasticsearch.ApiKey);
            elasticsearch.Base64ApiKey = change(elasticsearch.Base64ApiKey);
            dataSource.Put(elasticsearch);
        }

        if (dataSource.TryGet<PostgreSQLSourceMetadata>(out var postgreSql))
        {
            postgreSql.ConnectionString = change(postgreSql.ConnectionString);
            dataSource.Put(postgreSql);
        }
    }

    /// <summary>
    /// Fills in the credentials a data source misses, on a copy made to validate a change that can't enter them, such as one
    /// from a chat. An export leaves them out, and a person enters them on the data source's page.
    /// </summary>
    /// <param name="copy">The copy to validate. It is not saved.</param>
    public static void FillMissing(AIDataSource copy)
    {
        ArgumentNullException.ThrowIfNull(copy);

        if (copy.TryGet<ElasticsearchSourceMetadata>(out var elasticsearch))
        {
            // Read before a value is filled in, because it is told from the values when it isn't set.
            elasticsearch.AuthenticationType = elasticsearch.GetAuthenticationType();
            copy.Put(elasticsearch);
        }

        var hasUserName = !string.IsNullOrWhiteSpace(elasticsearch?.Username);

        Change(copy, value => string.IsNullOrWhiteSpace(value) ? "-" : value);

        if (!hasUserName && copy.TryGet(out elasticsearch))
        {
            // A password without a user name is an error of its own.
            elasticsearch.Password = null;
            copy.Put(elasticsearch);
        }
    }
}
