using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// The changes of a project an API request asks for, read as a whole before anything is saved.
/// </summary>
internal sealed class ProjectApiChanges
{
    private readonly ProjectApiUpdateRequest _request;

    private DateOnly? _targetEnd;
    private ProjectBillingMethod? _billing;
    private ProjectHealth? _health;

    private ProjectApiChanges(ProjectApiUpdateRequest request)
    {
        _request = request;
    }

    /// <summary>
    /// Gets the new start, if any.
    /// </summary>
    public DateOnly? StartDate { get; private set; }

    /// <summary>
    /// Gets the status to move to, if any.
    /// </summary>
    public ProjectStatus? Status { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the request changes anything besides the status.
    /// </summary>
    public bool ChangesValues
        => _request.Name is not null || _request.Description is not null || _request.TypeId is not null || _request.AccountId is not null
            || _request.StartDate is not null || _request.TargetEndDate is not null || _request.HoursScheduleId is not null || _request.ManagerUserId is not null
            || _request.Team is not null || _request.AgreementId is not null || _request.Currency is not null || _billing is not null
            || _health is not null || _request.HealthComment is not null;

    /// <summary>
    /// Reads a request.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="errors">Where the values that can't be read are added, by field.</param>
    /// <returns>The changes.</returns>
    public static ProjectApiChanges Read(ProjectApiUpdateRequest request, Dictionary<string, string[]> errors)
    {
        var changes = new ProjectApiChanges(request);

        if (request.StartDate is not null)
        {
            if (ProjectApiDates.TryParse(request.StartDate, out var day))
            {
                changes.StartDate = day;
            }
            else
            {
                errors[nameof(request.StartDate)] = ["Give the start as yyyy-MM-dd."];
            }
        }

        if (!string.IsNullOrWhiteSpace(request.TargetEndDate))
        {
            if (ProjectApiDates.TryParse(request.TargetEndDate, out var day))
            {
                changes._targetEnd = day;
            }
            else
            {
                errors[nameof(request.TargetEndDate)] = ["Give the target end as yyyy-MM-dd, or an empty text to clear it."];
            }
        }

        if (request.BillingMethod is not null)
        {
            if (ProjectsApiEndpoints.TryParse<ProjectBillingMethod>(request.BillingMethod, out var method))
            {
                changes._billing = method;
            }
            else
            {
                errors[nameof(request.BillingMethod)] = ["Give the billing method as TimeAndMaterials, FixedPrice, Retainer or NonBillable."];
            }
        }

        if (request.Health is not null)
        {
            if (ProjectsApiEndpoints.TryParse<ProjectHealth>(request.Health, out var parsed))
            {
                changes._health = parsed;
            }
            else
            {
                errors[nameof(request.Health)] = ["Give the health as Green, Amber or Red."];
            }
        }

        if (request.Status is not null)
        {
            if (ProjectsApiEndpoints.TryParse<ProjectStatus>(request.Status, out var parsed))
            {
                changes.Status = parsed;
            }
            else
            {
                errors[nameof(request.Status)] = ["Give a status from Planning, Active, OnHold, Completed, Closed and Cancelled."];
            }
        }

        return changes;
    }

    /// <summary>
    /// Changes the project as the request says.
    /// </summary>
    /// <param name="project">The project.</param>
    public void Apply(Project project)
    {
        project.Name = _request.Name is null ? project.Name : _request.Name.Trim();
        project.Description = _request.Description is null ? project.Description : ProjectsApiEndpoints.Empty(_request.Description);
        project.TypeId = _request.TypeId is null ? project.TypeId : ProjectsApiEndpoints.Empty(_request.TypeId);
        project.AccountId = _request.AccountId is null ? project.AccountId : ProjectsApiEndpoints.Empty(_request.AccountId);
        project.StartDate = StartDate ?? project.StartDate;
        project.TargetEndDate = _request.TargetEndDate is null ? project.TargetEndDate : _targetEnd;
        project.HoursScheduleId = _request.HoursScheduleId is null ? project.HoursScheduleId : ProjectsApiEndpoints.Empty(_request.HoursScheduleId);
        project.ManagerUserId = _request.ManagerUserId is null ? project.ManagerUserId : ProjectsApiEndpoints.Empty(_request.ManagerUserId);
        project.Team = ProjectsApiEndpoints.Team(_request.Team) ?? project.Team;
        project.AgreementId = _request.AgreementId is null ? project.AgreementId : ProjectsApiEndpoints.Empty(_request.AgreementId);
        project.Currency = _request.Currency is null ? project.Currency : ProjectsApiEndpoints.Empty(_request.Currency);
        project.BillingMethod = _billing ?? project.BillingMethod;
        project.Health = _health ?? project.Health;
        project.HealthComment = _request.HealthComment is null ? project.HealthComment : ProjectsApiEndpoints.Empty(_request.HealthComment);
    }
}
