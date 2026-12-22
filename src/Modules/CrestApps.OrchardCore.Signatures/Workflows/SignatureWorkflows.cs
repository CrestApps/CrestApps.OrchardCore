using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Signatures.ViewModels;
using Json.Schema;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Signatures.Workflows;

/// <summary>
/// Starts when a signature is requested, or a new link is sent for a request.
/// </summary>
public sealed class SignatureRequestedEvent : SignatureEventBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SignatureRequestedEvent"/> class.
    /// </summary>
    public SignatureRequestedEvent(IStringLocalizer<SignatureRequestedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(SignatureRequestedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Signature Requested"];
}

/// <summary>
/// Starts when a person signs a document through a signature request.
/// </summary>
public sealed class SignedEvent : SignatureEventBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SignedEvent"/> class.
    /// </summary>
    public SignedEvent(IStringLocalizer<SignedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(SignedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Document Signed"];
}

/// <summary>
/// Starts when a person declines to sign a document.
/// </summary>
public sealed class SignatureDeclinedEvent : SignatureEventBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SignatureDeclinedEvent"/> class.
    /// </summary>
    public SignatureDeclinedEvent(IStringLocalizer<SignatureDeclinedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(SignatureDeclinedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Signature Declined"];
}

/// <summary>
/// The base of the signature workflow events.
/// </summary>
public abstract class SignatureEventBase : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SignatureEventBase"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    protected SignatureEventBase(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Signatures"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Execute(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

/// <summary>
/// Asks a person to sign a document: makes a signature request on a record and e-mails the person a single-use link.
/// The link itself never enters the workflow; the request's id is the task's result. When the request was made but its
/// e-mail could not be sent, the task ends as <b>Not sent</b>, so the workflow can tell someone to send the link.
/// </summary>
public sealed class RequestSignatureTask : TaskActivity<RequestSignatureTask>
{
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;
    private readonly ISignatureRequestService _requests;

    /// <summary>
    /// Initializes a new instance of the <see cref="RequestSignatureTask"/> class.
    /// </summary>
    public RequestSignatureTask(
        IWorkflowExpressionEvaluator expressionEvaluator,
        ISignatureRequestService requests,
        IStringLocalizer<RequestSignatureTask> stringLocalizer)
    {
        _expressionEvaluator = expressionEvaluator;
        _requests = requests;
        S = stringLocalizer;
    }

    private IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Signatures"];

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Request Signature"];

    /// <summary>
    /// Gets or sets the kind of the record to sign, such as <c>Ticket</c>. Supports Liquid. A waiver is
    /// sent from its own page instead: this task doesn't know who the waiver signature would be for.
    /// </summary>
    public string OwnerKind
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the id of the record to sign. Supports Liquid.
    /// </summary>
    public string OwnerId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the title of the document. Supports Liquid.
    /// </summary>
    public string DocumentTitle
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the text of the document, as HTML. Supports Liquid.
    /// </summary>
    public string DocumentText
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the name of the person who signs. Supports Liquid.
    /// </summary>
    public string SignerName
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the e-mail address the link is sent to. Supports Liquid.
    /// </summary>
    public string SignerEmail
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Not sent"]), new Outcome(S["Failed"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var result = await _requests.CreateAsync(new SignatureRequestCreate
        {
            Owner = new RecordRef(await EvaluateAsync(OwnerKind, workflowContext), await EvaluateAsync(OwnerId, workflowContext)),
            DocumentTitle = await EvaluateAsync(DocumentTitle, workflowContext),

            // The text is HTML, so a value in it is encoded: what a visitor typed in a form can't hide a clause or add one.
            // The other values are plain text, encoded where they are shown.
            DocumentText = await EvaluateAsync(DocumentText, workflowContext, HtmlEncoder.Default),
            DocumentIsHtml = true,
            Signer = new SignatureSigner
            {
                Name = await EvaluateAsync(SignerName, workflowContext),
                Email = await EvaluateAsync(SignerEmail, workflowContext),
            },
            RequestedByName = S["Workflow"],
            SendEmail = true,
        });

        workflowContext.LastResult = result.Succeeded ? result.Request.ItemId : string.Join(" ", result.Errors);

        return Outcome(!result.Succeeded ? "Failed" : result.EmailSent ? "Done" : "Not sent");
    }

    private async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext, TextEncoder encoder = null)
        => string.IsNullOrWhiteSpace(expression) ? null : (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, encoder))?.Trim();
}

/// <summary>
/// The editor of the <see cref="SignatureRequestedEvent"/>.
/// </summary>
public sealed class SignatureRequestedEventDisplayDriver : ActivityDisplayDriver<SignatureRequestedEvent>
{
}

/// <summary>
/// The editor of the <see cref="SignedEvent"/>.
/// </summary>
public sealed class SignedEventDisplayDriver : ActivityDisplayDriver<SignedEvent>
{
}

/// <summary>
/// The editor of the <see cref="SignatureDeclinedEvent"/>.
/// </summary>
public sealed class SignatureDeclinedEventDisplayDriver : ActivityDisplayDriver<SignatureDeclinedEvent>
{
}

/// <summary>
/// The editor of the <see cref="RequestSignatureTask"/>.
/// </summary>
public sealed class RequestSignatureTaskDisplayDriver : ActivityDisplayDriver<RequestSignatureTask, RequestSignatureTaskViewModel>
{
    private static readonly LocalizationSource _recordSource = LocalizationSource.Create<RequestSignatureTaskDisplayDriver>("Record");
    private static readonly LocalizationSource _documentSource = LocalizationSource.Create<RequestSignatureTaskDisplayDriver>("Document");
    private static readonly LocalizationSource _signerSource = LocalizationSource.Create<RequestSignatureTaskDisplayDriver>("Signer");

    /// <inheritdoc/>
    public override IDisplayResult Edit(RequestSignatureTask activity, BuildEditorContext context)
        => Combine(
            Initialize<RequestSignatureTaskViewModel>("RequestSignatureTaskRecord_Fields_Edit", model => EditActivity(activity, model))
                .Location(l => l.Zone("Content", "1").Card(_recordSource, "10")),
            Initialize<RequestSignatureTaskViewModel>("RequestSignatureTaskDocument_Fields_Edit", model => EditActivity(activity, model))
                .Location(l => l.Zone("Content", "2").Card(_documentSource, "20")),
            Initialize<RequestSignatureTaskViewModel>("RequestSignatureTaskSigner_Fields_Edit", model => EditActivity(activity, model))
                .Location(l => l.Zone("Content", "3").Card(_signerSource, "30")));

    /// <inheritdoc/>
    protected override void EditActivity(RequestSignatureTask activity, RequestSignatureTaskViewModel model)
    {
        model.OwnerKind = activity.OwnerKind;
        model.OwnerId = activity.OwnerId;
        model.DocumentTitle = activity.DocumentTitle;
        model.DocumentText = activity.DocumentText;
        model.SignerName = activity.SignerName;
        model.SignerEmail = activity.SignerEmail;
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(RequestSignatureTaskViewModel model, RequestSignatureTask activity)
    {
        activity.OwnerKind = model.OwnerKind?.Trim();
        activity.OwnerId = model.OwnerId?.Trim();
        activity.DocumentTitle = model.DocumentTitle?.Trim();
        activity.DocumentText = model.DocumentText;
        activity.SignerName = model.SignerName?.Trim();
        activity.SignerEmail = model.SignerEmail?.Trim();
    }
}

/// <summary>
/// Triggers the signature workflow events, after the response is sent, so the signer doesn't wait for a workflow. The
/// signing link is never part of the input.
/// </summary>
internal sealed class SignatureWorkflowObserver : ISignatureObserver
{
    private readonly IWorkflowManager _workflows;

    public SignatureWorkflowObserver(IWorkflowManager workflows)
    {
        _workflows = workflows;
    }

    /// <inheritdoc/>
    public bool RunsAfterResponse => true;

    /// <inheritdoc/>
    public Task RequestedAsync(SignatureRequest request, string signUrl, CancellationToken cancellationToken = default)
        => Trigger(nameof(SignatureRequestedEvent), request);

    /// <inheritdoc/>
    public Task SignedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => Trigger(nameof(SignedEvent), request);

    /// <inheritdoc/>
    public Task DeclinedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => Trigger(nameof(SignatureDeclinedEvent), request);

    private async Task Trigger(string name, SignatureRequest request)
    {
        var input = new Dictionary<string, object>
        {
            ["SignatureRequestId"] = request.ItemId,
            ["OwnerKind"] = request.Owner.Kind,
            ["OwnerId"] = request.Owner.Id,
            ["DocumentTitle"] = request.DocumentTitle,
            ["SignerName"] = request.Evidence?.SignerName ?? request.Signer.Name,
            ["SignerEmail"] = request.Signer.Email,
            ["Status"] = request.Status.ToString(),
            ["DeclineReason"] = request.DeclineReason,
        };

        await _workflows.TriggerEventAsync(name, input, request.ItemId);
    }
}

internal sealed class SignatureRequestedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(SignatureRequestedEvent);

    protected override string Category => "Signatures";

    protected override string DisplayText => "Signature Requested";

    protected override string Description => "Starts when a signature is requested or a new signing link is sent";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context) => [];
}

internal sealed class SignedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(SignedEvent);

    protected override string Category => "Signatures";

    protected override string DisplayText => "Document Signed";

    protected override string Description => "Starts when a person signs a document through a signature request";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context) => [];
}

internal sealed class SignatureDeclinedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(SignatureDeclinedEvent);

    protected override string Category => "Signatures";

    protected override string DisplayText => "Signature Declined";

    protected override string Description => "Starts when a person declines to sign a document";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context) => [];
}

internal sealed class RequestSignatureTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(RequestSignatureTask);

    protected override string Category => "Signatures";

    protected override string DisplayText => "Request Signature";

    protected override string Description => "Asks a person to sign a document by e-mailing them a single-use signing link";

    protected override IEnumerable<string> Outcomes => ["Done", "Not sent", "Failed"];

    protected override IEnumerable<string> RequiredProperties => ["OwnerKind", "OwnerId", "DocumentTitle", "DocumentText", "SignerName", "SignerEmail"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("OwnerKind", WorkflowActivitySchemaBuilders.String("The kind of the record signed, such as Ticket. Not WaiverDocument: a waiver is sent from its own page, because this task records no waiver signature. A plain string that supports Liquid."));
        yield return ("OwnerId", WorkflowActivitySchemaBuilders.String("The id of the record signed. A plain string that supports Liquid."));
        yield return ("DocumentTitle", WorkflowActivitySchemaBuilders.String("The title of the document. A plain string that supports Liquid."));
        yield return ("DocumentText", WorkflowActivitySchemaBuilders.String("The text of the document, as HTML. A plain string that supports Liquid."));
        yield return ("SignerName", WorkflowActivitySchemaBuilders.String("The name of the person who signs. A plain string that supports Liquid."));
        yield return ("SignerEmail", WorkflowActivitySchemaBuilders.String("The e-mail address the signing link is sent to. A plain string that supports Liquid."));
    }
}
