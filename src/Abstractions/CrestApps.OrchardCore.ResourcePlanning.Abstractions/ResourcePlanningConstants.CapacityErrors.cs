namespace CrestApps.OrchardCore.ResourcePlanning;

static partial class ResourcePlanningConstants
{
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
}
