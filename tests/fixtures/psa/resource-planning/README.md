# Capacity (WP10-T00)

Golden cases for `ICapacityService` and the demand-versus-capacity cells of Resource Planning (plan M12 D, E and O; testing section M: "Capacity math with time zones and DST; absences; overlapping allocations"). Written by an independent fixture agent, 2026-12-03, before any Resource Planning code exists (D-18). The implementing agent never edits these files; if a value looks wrong, stop and ask.

One file, `capacity.json`, with 53 cases: 33 capacity cases, 10 demand and utilization cases, 10 refused inputs.

## How the expected values were obtained

Every case was also worked by hand. The hand capacity totals of the capacity cases (and the utilization of the two utilization cases) are asserted in the generator, which stops on any difference. The demand cells were checked by hand against the output. The values were computed by an independent tool written for this set in Python 3.12.2 (standard library, `zoneinfo` with IANA tzdata 2026b), kept outside the repository with the other fixture tools. It never ran CrestApps code. It has two separate implementations, and a case was written only when both agreed:

1. **Interval method.** Local times become UTC through `zoneinfo`. Shifts, contract blocks and absences are intervals, and capacity comes from elapsed-minute arithmetic on them.
2. **Minute-set method.** Local times become UTC through DST rules written by hand for the three zones used:
   - US: from the second Sunday of March 02:00 local to the first Sunday of November 02:00 local.
   - EU: from the last Sunday of March 01:00 UTC to the last Sunday of October 01:00 UTC.
   - Kolkata: +05:30 all year.

   Every working minute becomes an element of a set, and absences are set differences.

Tool files: `fixture-tools/resource-planning/capacity.py` (both methods, the demand rules and the validation) and `generate.py` (the cases).

The demand spreading rule has no time arithmetic, so both methods share it. Its defining properties are checked for every allocation: the parts add up to the total, differ by at most one minute, and never increase from one day to the next.

## Case schema

```json
{"id": "...", "description": "...", "timeZone": "America/New_York",
 "input": {
   "week": "2026-12-21",
   "contractMinutesPerDay": 480, "workDays": ["Mon", "Tue", "Wed", "Thu", "Fri"],
   "holidays": ["2026-12-25"],
   "absences": [{"date": "2026-12-24", "minutes": 240}, {"date": "2026-12-22"},
                {"start": "2026-12-23T13:00", "end": "2026-12-23T15:30"}],
   "timeOff": [{"start": "2026-12-28", "end": "2026-12-30"}],
   "allocations": [{"id": "al-a", "kind": "Hard", "start": "2026-12-21", "end": "2026-12-23", "minutesPerDay": 240}],
   "demandKinds": ["Hard", "Soft"]},
 "expected": {"capacityMinutes": 1680, "days": [{"date": "2026-12-21", "capacityMinutes": 480}]}}
```

### `input`

| Field | Type | Meaning |
| --- | --- | --- |
| `week` | pure date | The view is the 7 local dates starting on this date. The cases always give a Monday. |
| `range` | `{start, end}` pure dates | Instead of `week`: the view from `start` to `end`, both included. |
| `contractMinutesPerDay` + `workDays` | integer, `["Mon", ...]` | Contract: that many minutes on each listed weekday. |
| `contractMinutesPerWeek` + `workDays` | integer, `["Mon", ...]` | Contract (the plan's `CapacityProfile.WeeklyMinutes`): the weekly minutes split over the listed weekdays (interpretation 3). |
| `shifts[]` | array | Shift pattern entries `{days: ["Mon", ...], start: "HH:mm", end: "HH:mm", breakMinutes?}` and/or dated shifts `{date, start, end, breakMinutes?}`, all local wall times. |
| `holidays` | pure dates, optional | Company non-working days. |
| `absences[]` | optional | `{date}`: the whole day. `{date, minutes}`: a partial absence of that many minutes. `{start, end}`: a timed absence between two local `YYYY-MM-DDTHH:mm` times. |
| `timeOff[]` | optional | Approved time off `{start, end}`: whole days, both included. |
| `allocations[]` | optional | `{id, kind: "Hard" or "Soft", start, end (pure dates, both included), minutesPerDay or totalMinutes, status?: "Active" (default) or "Released"}`. |
| `demandKinds` | optional | Which allocation kinds count as demand. Missing means both. |

Give exactly one capacity source: `contractMinutesPerDay`, `contractMinutesPerWeek` or `shifts`.

### `expected`

Either `{"error": "<code>"}` or:

| Field | Type | Meaning |
| --- | --- | --- |
| `capacityMinutes` | integer | The sum of the view's daily capacity. |
| `days[]` | when there are no `allocations` | `{date, capacityMinutes}` for every date of the view, zeros included. |
| `cells[]` | when there are `allocations` | `CapacityCell {date, capacityMinutes, demandMinutes}` for every date of the view. |
| `demandMinutes` | integer, with `cells` | The sum of the cells' demand. |
| `overallocatedDates` | pure dates, with `cells` | Dates where `demandMinutes > capacityMinutes` (strictly). |
| `utilizationPercent` | decimal string or null, with `cells` | `100 x demandMinutes / capacityMinutes` over the view, 2 places, midpoint away from zero. Null when the capacity is 0. |

**Comparison rule:** the test compares every field present in `expected` and only those. The guide's worked example (`holiday-and-half-day`) is kept verbatim with only `capacityMinutes`. `holiday-and-half-day-days` repeats it with the days.

**Error codes:**

| Code | Refused when |
| --- | --- |
| `capacity-source` | Not exactly one capacity source is given. |
| `negative-minutes` | A contract, absence or break has negative minutes. |
| `invalid-shift` | A shift's end equals its start, or its break is not shorter than the shift. |
| `overlapping-shifts` | Two shifts overlap in time. |
| `allocation-amount` | An allocation has neither or both of `minutesPerDay` and `totalMinutes`. |
| `non-positive-allocation` | An allocation's minutes are 0 or less. |
| `end-before-start` | An allocation, time off, timed absence or range ends before it starts. |
| `no-working-days` | A `totalMinutes` allocation's range holds no working day. |

Each refused case has exactly one problem.

## Interpretations

The plan says capacity per person per day = contracted hours (Staff or Workforce) minus time off, holidays and calendar absences, and demand = allocations (M12 D). It names `CapacityCell {Date, CapacityMinutes, DemandMinutes}` and `Allocation {..., MinutesPerDay or TotalMinutes, Kind(Soft, Hard), Status}` (M12 E). The points below settle what it leaves open.

1. **Days are the person's local dates.** The case `timeZone` is the person's zone. Each person's capacity is counted in their own local dates, so the "same week" in New York, Berlin and Kolkata is that person's own Monday to Sunday (`tz-*` cases).
2. **Contract minutes per day** are fixed minutes on each work day. DST does not change them (`dst-contract-unaffected`).
3. **Weekly contract split.** `contractMinutesPerWeek` is divided by the number of work days. The remainder goes one minute at a time to the earliest work days in Monday-to-Sunday order, whatever order `workDays` lists them in. A holiday removes that day's share, and the week is not split again (`contract-weekly-minutes-uneven`: 667 + 667 + 666, Friday holiday leaves 1,334).
4. **The contract block.** For timed absences only, a contract day is one block that starts at 09:00 local and lasts the day's contract minutes. A timed absence takes its overlap with that block (`contract-timed-absence`, `contract-timed-absence-multi-day`).
5. **Shifts.** Pattern shifts (`days`) and dated shifts (`date`) add up. A shift whose `end` is not after its `start` ends the next day. A shift's length is the real elapsed time between its local start and end, so a shift across a DST switch is an hour shorter (spring) or longer (autumn). Its capacity is that length minus `breakMinutes`. **A shift belongs entirely to the local date it starts on**, including the hours after midnight. A view counts the shifts that start inside it: the Sunday-night shift before a Monday-to-Sunday week is outside it, and the last Sunday-night shift is inside it (`shift-overnight-attribution`).
6. **Local times that do not exist or happen twice.** A local time skipped by a spring switch moves forward by the gap (02:30 becomes 03:30 daylight time). An ambiguous local time in an autumn switch uses the earlier offset, which is daylight time. This is NodaTime's lenient resolver, as Orchard Core's `ILocalClock` uses (`dst-us-spring-skipped-start`: 420; `dst-us-fall-ambiguous-start`: 540).
7. **Whole-day removals.** A holiday, a full-day absence (`{date}`) or a time-off day sets that date's capacity to 0, including the whole of any overnight shift that starts on it. A holiday on the date where an overnight shift ends removes nothing (`shift-overnight-holidays`). Removals on dates with no scheduled work change nothing.
8. **Partial and timed absences.** Timed absences are first merged, so overlapping ones count once. For each date that is not removed by rule 7, capacity = `max(0, sum of (shift length - break) - overlap of the merged timed absences with those shifts' (or the contract block's) elapsed time - partial absence minutes of that date)`. A day never goes below 0 (`contract-absences-exceed-day`, `shift-timed-absences-overlap-each-other`). A timed absence after midnight reduces the shift that started the evening before (`shift-timed-absence-after-midnight`).
9. **Working days for demand.** A working day is a date with scheduled work (a contract work day with more than 0 minutes, or a date on which at least one shift starts) that is not a holiday. Time off and absences do **not** remove a working day. Demand stays on those days, and the drop in capacity shows as an overallocated date: the conflict the plan says time-off approval must raise (`demand-spread-skips-holiday-not-time-off`, `utilization-zero-capacity`).
10. **Allocation amounts.** `minutesPerDay` applies on every working day in the allocation's range. `totalMinutes` is spread over the working days of the allocation's **whole** range, even where the view shows only part of it (`demand-allocation-wider-than-view`). Each of the `n` days gets `floor(total / n)`, and the first `total mod n` days in date order get one minute more (`demand-total-spread-remainder`: 1,000 over 3 days = 334, 333, 333). A `totalMinutes` allocation whose range has no working day is refused (`no-working-days`). A `minutesPerDay` allocation over such a range simply adds nothing.
11. **Which allocations count.** Allocations with `status` `Released` add nothing; the plan releases allocations of cancelled work (`demand-released-ignored`). `demandKinds` selects the kinds counted. With `["Hard"]`, `overallocatedDates` is the hard over-capacity check that needs `OverrideOverallocation` (`demand-hard-only`). Overlapping allocations add up.
12. **Utilization** of a view = total demand / total capacity x 100. It is a decimal string with 2 places, midpoint away from zero (`125.125` gives `"125.13"`), and null when the capacity is 0.
13. **Overlapping shifts** are refused, never merged. The check covers the shifts that start in the view and on the day before it.

## Case index

| Case | Zone | What it proves |
| --- | --- | --- |
| `holiday-and-half-day` | America/New_York | Guide 4.2 worked example, verbatim: 1,680 |
| `holiday-and-half-day-days` | America/New_York | The worked example per day |
| `contract-full-week` | America/New_York | 5 x 480 = 2,400 |
| `contract-four-day-week` | America/New_York | 600 minutes Monday to Thursday |
| `contract-weekend-holiday-and-absence-no-effect` | America/New_York | Removals on non-work days change nothing |
| `contract-full-day-absence` | America/New_York | `{date}` absence removes the day |
| `contract-absences-exceed-day` | America/New_York | Partial absences over the day leave 0; a 0-minute absence is allowed |
| `contract-holiday-and-absence-same-day` | America/New_York | No double removal |
| `contract-time-off-across-weeks` | America/New_York | Time off over a two-week `range` |
| `contract-weekly-minutes` | America/New_York | 2,250 a week = 450 a day |
| `contract-weekly-minutes-uneven` | America/New_York | Weekly split remainder; holiday removes a share |
| `contract-timed-absence` | America/New_York | Timed absences against the 09:00 contract block |
| `contract-timed-absence-multi-day` | America/New_York | A timed absence over three days |
| `shift-day-with-break` | America/New_York | Break subtracted |
| `shift-split-shift` | America/New_York | Two shifts on one day |
| `shift-overnight-attribution` | America/New_York | Overnight shifts belong to their start date |
| `shift-overnight-holidays` | America/New_York | Holiday on start date removes; on end date does not |
| `shift-dated-explicit` | America/New_York | Dated shifts, overnight with break, Sunday |
| `shift-timed-absence-after-midnight` | America/New_York | Timed absence against the after-midnight part of a shift |
| `shift-timed-absences-overlap-each-other` | America/New_York | Overlapping timed absences count once |
| `shift-time-off-and-full-day-absence` | America/New_York | Time off and full-day absence on shift days |
| `tz-us-spring-week-new-york` | America/New_York | US spring switch week: Saturday night 420; 2,820 |
| `tz-us-spring-week-berlin` | Europe/Berlin | Same week, no switch: 2,880 |
| `tz-us-spring-week-kolkata` | Asia/Kolkata | Same week, no DST: 2,880 |
| `tz-eu-spring-week-new-york` | America/New_York | EU switch week, no switch in New York: 2,880 |
| `tz-eu-spring-week-berlin` | Europe/Berlin | EU spring switch week: Saturday night 420; 2,820 |
| `tz-eu-spring-week-kolkata` | Asia/Kolkata | Same week, no DST: 2,880 |
| `dst-us-fall-back-new-york` | America/New_York | US autumn switch: Saturday night 540; 2,940 |
| `dst-eu-fall-back-berlin` | Europe/Berlin | EU autumn switch: Saturday night 540; 2,940 |
| `dst-eu-fall-back-week-in-new-york` | America/New_York | Same week in New York: 2,880 |
| `dst-us-spring-skipped-start` | America/New_York | Skipped local start time: 420 |
| `dst-us-fall-ambiguous-start` | America/New_York | Ambiguous local start time: 540 |
| `dst-contract-unaffected` | America/New_York | Contracts ignore DST |
| `demand-hard-and-soft-per-day` | America/New_York | Overlapping hard and soft per-day allocations; weekend days not counted; overallocation |
| `demand-hard-only` | America/New_York | Hard-only demand (hard over-capacity check) |
| `demand-soft-only` | America/New_York | Soft-only demand |
| `demand-total-spread-remainder` | America/New_York | Spreading with remainder; range starting on a weekend |
| `demand-spread-skips-holiday-not-time-off` | America/New_York | Holiday skipped, time off not; overallocated time-off day |
| `demand-allocation-wider-than-view` | America/New_York | Spread over the allocation's own range; month-long per-day allocation |
| `demand-released-ignored` | America/New_York | Released allocation ignored |
| `demand-shift-worker` | America/New_York | Shift-start dates are working days; holiday skipped |
| `utilization-midpoint-rounds-away` | America/New_York | 125.125 gives "125.13" |
| `utilization-zero-capacity` | America/New_York | Null utilization; every allocated day overallocated |
| `error-negative-contract` | America/New_York | `negative-minutes` |
| `error-negative-absence` | America/New_York | `negative-minutes` |
| `error-two-capacity-sources` | America/New_York | `capacity-source` |
| `error-overlapping-shifts` | America/New_York | `overlapping-shifts` |
| `error-zero-length-shift` | America/New_York | `invalid-shift` |
| `error-break-not-shorter-than-shift` | America/New_York | `invalid-shift` |
| `error-allocation-both-amounts` | America/New_York | `allocation-amount` |
| `error-allocation-zero` | America/New_York | `non-positive-allocation` |
| `error-allocation-end-before-start` | America/New_York | `end-before-start` |
| `error-total-over-no-working-days` | America/New_York | `no-working-days` |
