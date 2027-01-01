using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Subscriptions.AI;

/// <summary>
/// Retries a site provisioning job, or closes one whose site was created by hand, with the rules of
/// Subscriptions › Site provisioning (<see cref="TenantProvisioningJobActions"/>, which the page's Retry and Mark as
/// created actions now call too).
/// </summary>
/// <remarks>
/// A retry is queued, not run inline: the job is reset and saved, and the Tenant Provisioning background task, which runs
/// every minute, creates the site. The page runs the setup inside its request; a chat call shares one service scope for
/// the whole message and a tenant setup can take minutes, so the tool leaves it to the task and says so.
/// </remarks>
internal sealed class ResolveSiteProvisioningJobTool : SubscriptionsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "resolveSiteProvisioningJob";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "jobId": {
          "type": "string",
          "description": "The job's id, from listSiteProvisioningJobs."
        },
        "action": {
          "type": "string",
          "enum": ["retry", "markCreated"],
          "description": "retry to try creating the site again; markCreated to close a job that was abandoned or needs attention and whose site exists: it was created by hand, or the job could not record it."
        },
        "siteUrl": {
          "type": "string",
          "description": "For markCreated: the address of the site, such as https://bluebird.example.com. The customer sees it as their site."
        }
      },
      "required": ["jobId", "action"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Retries a site provisioning job now (action: retry), or closes a job that was abandoned or needs attention and whose site exists, with its URL (action: markCreated). Retry is refused once the job no longer holds the administrator password; the answer then tells whether the site exists already or has to be created with the tenant tools before the job is marked created.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var action = ReadString(arguments, "action");

        if (action is not ("retry" or "markCreated"))
        {
            return "Nothing was done: action must be retry or markCreated.";
        }

        var jobId = ReadString(arguments, "jobId");

        if (jobId is null)
        {
            return "Nothing was done: give the job's jobId. Use listSiteProvisioningJobs to find it.";
        }

        var store = services.GetRequiredService<ITenantProvisioningJobStore>();
        var job = await store.FindByIdAsync(jobId, cancellationToken);

        if (job is null)
        {
            return $"Nothing was done: no site provisioning job has the id '{jobId}'. Use listSiteProvisioningJobs to find it.";
        }

        if (action == "retry")
        {
            if (job.Status == TenantProvisioningStatus.Succeeded)
            {
                return $"Nothing was done: the site '{job.TenantName}' has already been created.";
            }

            if (job.Status == TenantProvisioningStatus.Running)
            {
                return $"Nothing was done: the site '{job.TenantName}' is being created right now. Check again with listSiteProvisioningJobs in a minute.";
            }

            if (job.Status == TenantProvisioningStatus.AwaitingPayment)
            {
                return $"Nothing was done: the site '{job.TenantName}' waits for its payment, and is created once that arrives. Don't create it by hand. If it was paid somewhere the site doesn't see, or won't be, use the job's actions on the Site provisioning page.";
            }

            if (!TenantProvisioningJobActions.CanRetry(job))
            {
                if (await services.GetRequiredService<TenantProvisioningFollowUp>().HasUnrecordedSiteAsync(job, cancellationToken))
                {
                    return $"Nothing was done: the site '{job.TenantName}' exists already, so don't create it again. It isn't recorded for the customer: {job.LastError} Check the site under Tenants. If it is this customer's site, use action markCreated with its URL.";
                }

                return $"Nothing was done: the job for '{job.TenantName}' no longer holds the administrator password, so the site can't be created automatically.{(string.IsNullOrEmpty(job.LastError) ? string.Empty : $" It stopped with: {job.LastError}")} If the customer paid for the site, create it by hand with the tenant tools, then use action markCreated with its URL.";
            }

            TenantProvisioningJobActions.PrepareRetry(job);

            await store.UpdateAsync(job, cancellationToken);

            if (await CommitAsync(services, cancellationToken) is { } retryError)
            {
                return retryError;
            }

            return Json(new
            {
                id = job.ItemId,
                tenantName = job.TenantName,
                status = "queued",
                message = $"The job for '{job.TenantName}' was reset and queued. The Tenant Provisioning background task tries to create the site within about a minute; check the outcome with listSiteProvisioningJobs.",
            });
        }

        if (!TenantProvisioningJobActions.CanMarkCreated(job))
        {
            return $"Nothing was done: only a job that was abandoned or needs attention can be marked as created, and the job for '{job.TenantName}' is {ToCamel(job.Status.ToString())}.{(TenantProvisioningJobActions.CanRetry(job) ? " Retry it instead." : string.Empty)}";
        }

        var siteUrl = ReadString(arguments, "siteUrl");

        if (siteUrl is null ||
            !Uri.TryCreate(siteUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https"))
        {
            return "Nothing was done: give the siteUrl of the site, a full http or https address. The customer sees it as their site.";
        }

        var followUp = services.GetRequiredService<TenantProvisioningFollowUp>();
        var requestHost = services.GetService<IHttpContextAccessor>()?.HttpContext?.Request.Host.Host;

        if (await followUp.NeedsSiteAddressAsync(job, siteUrl, requestHost, cancellationToken))
        {
            return $"Nothing was done: a tenant that this job didn't create has that address, or the name '{job.TenantName}'. Give the siteUrl of this customer's own site.";
        }

        if (await followUp.IsSiteOfAnotherOriginAsync(job, siteUrl, requestHost) &&
            !await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(caller, TenantPermissions.ManageTenants))
        {
            return "Nothing was done: the site at that address was not created by this job. Somebody who can manage tenants has to mark the job as created.";
        }

        var before = job.IsWaitingForPerson ? "still needs attention" : "is still abandoned";

        TenantProvisioningJobActions.MarkCreated(job, siteUrl, services.GetRequiredService<IClock>().UtcNow);

        var link = await followUp.SaveHandMadeSiteAsync(
            job,
            requestHost,
            services.GetRequiredService<YesSqlSession>(),
            cancellationToken);

        if (link == HandMadeSiteLink.NotSaved)
        {
            // The session of this message was canceled with the save and saves nothing more.
            return $"The job for '{job.TenantName}' could not be saved, so it {before}. The log has the error. Retry in your next message.";
        }

        var warning = link switch
        {
            HandMadeSiteLink.SiteNotFound => " No site of this purchase was found at that address, so it isn't linked to the subscription and won't be suspended if the customer stops paying. Tell the user to disable it under Tenants when that happens.",
            HandMadeSiteLink.StateNotChanged => " It is linked to the subscription, but it could not be suspended or enabled as the subscription asks. Tell the user to do that under Tenants.",
            HandMadeSiteLink.SiteDisabled => " The site is disabled, and stays off until the user enables it under Tenants.",
            _ => string.Empty,
        };

        return Json(new
        {
            id = job.ItemId,
            tenantName = job.TenantName,
            status = ToCamel(job.Status.ToString()),
            siteUrl = job.SiteUrl,
            completed = await LocalTimeAsync(services, job.CompletedUtc),
            message = $"The job for '{job.TenantName}' was marked as created; the customer now sees the site at {job.SiteUrl}.{warning}",
        });
    }
}
