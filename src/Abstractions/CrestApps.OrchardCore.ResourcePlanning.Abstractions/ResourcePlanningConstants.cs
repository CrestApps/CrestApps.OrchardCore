namespace CrestApps.OrchardCore.ResourcePlanning;

/// <summary>
/// The constants of Resource Planning.
/// </summary>
public static class ResourcePlanningConstants
{
    /// <summary>
    /// The YesSql collection allocations and capacity profiles are kept in.
    /// </summary>
    public const string CollectionName = "ResourcePlanning";

    /// <summary>
    /// The most work items one source returns for one query, so a board over many people stays bounded.
    /// </summary>
    public const int MaxWorkItems = 5000;

    /// <summary>
    /// The group of the site settings of Resource Planning.
    /// </summary>
    public const string SettingsGroupId = "resource-planning";

    /// <summary>
    /// The start of the name of the lock of a person's or a work role's allocations.
    /// </summary>
    public const string LockPrefix = "ResourcePlanning.";

    /// <summary>
    /// The record kind of allocations.
    /// </summary>
    public const string AllocationRecordKind = "Allocation";

    /// <summary>
    /// The most days a capacity request covers.
    /// </summary>
    public const int MaxDays = 400;

    /// <summary>
    /// The names of the recipe and deployment steps.
    /// </summary>
    public static class RecipeSteps
    {
        /// <summary>
        /// Capacity profiles.
        /// </summary>
        public const string CapacityProfiles = "CapacityProfiles";

        /// <summary>
        /// Allocations.
        /// </summary>
        public const string Allocations = "Allocations";
    }

    /// <summary>
    /// The local time a contract day starts at, when a timed absence is set against it.
    /// </summary>
    public static readonly TimeOnly ContractDayStart = new(9, 0);

    /// <summary>
    /// Why the capacity calculator refuses an input.
    /// </summary>
    public static class CapacityErrors
    {
        /// <summary>Not exactly one source of working time: a contract by the day, by the week, or shifts.</summary>
        public const string CapacitySource = "capacity-source";

        /// <summary>A contract, absence or break has negative minutes.</summary>
        public const string NegativeMinutes = "negative-minutes";

        /// <summary>A shift ends when it starts, or its break is not shorter than it.</summary>
        public const string InvalidShift = "invalid-shift";

        /// <summary>Two shifts overlap in time.</summary>
        public const string OverlappingShifts = "overlapping-shifts";

        /// <summary>An allocation has neither or both of minutes per day and total minutes.</summary>
        public const string AllocationAmount = "allocation-amount";

        /// <summary>An allocation's minutes are 0 or less.</summary>
        public const string NonPositiveAllocation = "non-positive-allocation";

        /// <summary>An allocation, time off, timed absence or range ends before it starts.</summary>
        public const string EndBeforeStart = "end-before-start";

        /// <summary>A total-minutes allocation's range holds no working day.</summary>
        public const string NoWorkingDays = "no-working-days";
    }

    /// <summary>
    /// The feature identifiers.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// Resource Planning.
        /// </summary>
        public const string ResourcePlanning = "CrestApps.OrchardCore.ResourcePlanning";
    }
}
