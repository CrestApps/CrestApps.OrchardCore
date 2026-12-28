# 12. Contact center scheduling with fewer paid hours

Status: plan, not started (2026-12-28). Nothing described under "Work" is built. Checked against `main` at 159a3d2b, and against the open pull requests #1319 (5e474404), #1558 (22254a30) and #1706 (92ba0cf9) at their heads on that date.

This plan gives contact center planners a forecast they can measure, staffing worked out for agents with several skills at once, and a shift schedule proposed at the lowest number of paid hours that still meets the service goal. A planner always decides: the software proposes, compares and explains, and never publishes. Maintainer's decision: agreed, build call-center scheduling that aims for 5% fewer paid hours, with multi-skill forecasting and shift optimization.

## Contents

1. [Outcome and limits](#1-outcome-and-limits)
2. [What exists today](#2-what-exists-today)
3. [Gaps](#3-gaps)
4. [Definition of complete](#4-definition-of-complete)
5. [Design and where the code goes](#5-design-and-where-the-code-goes)
6. [Work](#6-work)
7. [Tests](#7-tests)
8. [Risks and the hardest part](#8-risks-and-the-hardest-part)
9. [What needs a person](#9-what-needs-a-person)
10. [Dependencies and shared work](#10-dependencies-and-shared-work)
11. [Open questions](#11-open-questions)
12. [Assumptions and what was not verified](#12-assumptions-and-what-was-not-verified)

## 1. Outcome and limits

### 1.1 What it is

- Forecasts of contacts and handle time per half hour, with a range as well as a number, from several models chosen by a measured backtest at the lead time the planner really uses.
- Staffing for a group of queues and agents together: a simulator that makes the same choices as the Contact Center router finds the fewest agents of each skill mix that meet every queue's goal.
- Shift proposals that place shifts, start times, breaks and people together, within labor rules, contracts, availability and time off, at the lowest paid hours, with preferences and fairness as weighted goals.
- A comparison of the current plan with the proposal (hours, cost, service, broken rules, who changes) that a planner accepts whole, in part or not at all.
- The same during the day: an updated forecast, suggested break moves, and voluntary overtime or time off to offer.
- A measurement that anyone can repeat, and a trial at a real tenant.

### 1.2 What "5% fewer paid hours" means

The 5% is an aim to be tested, not a promise. It is always stated with these five things fixed:

| Term | Definition |
|---|---|
| Paid hours | Every paid minute on the schedule: work, paid breaks, meetings and training in shifts, and planned overtime. The shift of a person who turns out to be absent stays counted, and nothing is added on top for absence, so it is never counted twice. Hours a contract guarantees but the schedule leaves unused are added, because they are paid. Overtime hours count once here; their higher price is reported beside it as cost, so hours are never "saved" by moving them to overtime. |
| Same starting point | Both schedules are made from the same data, 14 days before the week begins, for the same people, contracts, rules and time off. |
| Same demand | Both schedules are judged on the same contacts and the same absences: the same simulated ones, or the same real held-back weeks. |
| Same service | Per planning group and week, as the average of at least 200 simulated repeats: (a) the week's service level is at least the group's goal; (b) no more than 5% of open half hours are expected to fall more than 20 points below the goal; (c) the abandon rate is no more than 0.5 points above the comparison schedule's; (d) neither is the share sent to voicemail or a callback, because those contacts are left out of the service level and could otherwise hide a shortage. Service level uses the definition the reports already use: answered within the threshold, over answered plus abandoned. (e) the week's average occupancy is no higher than the planning group's highest occupancy (default 85%; the lowest one in a pool), which today's staffing enforces. Without (e) a large center 'saves' only by working agents harder *(calculated: at 200 erlangs, 80% in 20 seconds needs 210 agents and the 85% limit 236)*. If the new schedule misses (a) to (e) in more of a center's weeks than B1 does, that center's saving counts as zero, or stays as it is when already below zero. |
| Compared with | **B1**: today's forecasting, Erlang staffing and OR-Tools solver after the defects of phase P0 are fixed and with its inputs set correctly. **B0**, the code exactly as on `main`, is reported too, always with its service: it can use *fewer* hours than B1 because it leaves work uncovered (G1). A change in hours that comes from fixing a defect or a wrong setting is never counted as the optimizer's. B1 gets the same machine, time budget (beyond today's 300-second limit if needed) and allowed start times (one template per start) as the new engine, and the table says for each center whether OR-Tools answered or the built-in solver was kept. |
| Fair tuning | Each engine has one demand multiplier per center. It is chosen on weeks before the held-back ones, as the smallest that meets the service, and then left alone. Choosing it on the weeks being judged would flatter both. The multiplier may be below 1. Neither engine reads a made-up center's true settings: both estimate handle time, patience and absence from its history. |
| The number | For each held-back week, B1's hours minus the new hours, over B1's hours. These are averaged over a center's weeks and then over centers, each center counting the same. The reduction of all hours together is given beside it. |
| Which centers | Chosen by the keeper of the sealed set before the run. The number that has to pass is the average over at least 8 centers whose **headroom** (1.3) is 5% or more, worked out before the new engine runs. The average over *all* centers, and how many were left out, is always printed next to it. |
| How sure | A 95% interval that treats the center as the unit: a bootstrap that draws centers and then weeks within them. The weeks of one center resemble each other, so drawing weeks alone would claim more certainty than there is. With so few centers a bootstrap also tends to be too narrow, so the t interval over the center averages is worked out too, and the wider one counts. |

Wording allowed in the docs, always with "in simulation" until A15 is met: "5% fewer paid hours" only when the lower end of the interval is at least 5%. When the mean is at least 5% and the lower end is above zero, the docs give the mean and the interval. Otherwise they give the measured number, whatever it is.

### 1.3 When 5% can't be reached

- **Small centers.** When most half hours sit at the minimum number of people the site insists on (for example two people always present), hours can't fall however good the forecast is.
- **Contracts.** Guaranteed weekly hours are paid whether or not there is work. If contracted hours exceed what the work needs, the schedule can only move hours.
- **One skill, flat demand, already good shifts.** Pooling and flexible starts have nothing to work on.
- The product says this itself: the **headroom** (work item 12-P2-7) is the gap between B1's hours and a proven lower bound, as a share of B1's hours. When it is below 5%, the page says that 5% is not possible here, and why. The reverse does not hold: the bound ignores the service goal, so it sits far below any real schedule, and headroom of 5% or more does not show that 5% can be reached. It cannot detect the third case above.

### 1.4 Out of scope

- Publishing, moving or cancelling a shift without a person's decision.
- Scoring, ranking or disciplining agents. Individual speed or quality is not an input (decision D9).
- Changing how contacts are routed, or changing agents' queue sign-ins to fit the schedule.
- Simulating paced outbound dialing. Time agents spend on campaigns is taken off their availability from history; see open question Q6.
- E-mail and task backlogs carried across days. The present plan already defers them.
- Legal rule presets. The labor rules feature ships none on purpose (WD10 of the [workforce plan](../workforce/workforce-management-plan.md)).
- Week-by-week capacity of projects and tickets, which pull request #1558 adds as Resource Planning.

## 2. What exists today

Verified by reading the files on `main`. One thing was also run: gap G1, with a temporary test on a build of `main` (section 12). Statements marked *(calculated)* are arithmetic from the code.

### 2.1 Forecasting

| Part | What it does | Where |
|---|---|---|
| Input | 15-minute queue statistics, read in the staffing team's time zone and added up over the planning group's queues, optionally for one channel. It reads `HistoryWeeks` (default 8, up to 104 in the editor) before the first forecast day. | [ForecastService.cs](../../../src/Modules/CrestApps.OrchardCore.Workforce.ContactCenter/Services/Forecasting/ForecastService.cs) |
| Daily models | Two. *Weighted history*: the same weekday over the last weeks, weights falling linearly. *Holt-Winters*: additive, 7-day season, fixed smoothing 0.3 (level), 0.05 (trend) and 0.2 (season), started from the first two weeks. | [ForecastEngine.cs](../../../src/Modules/CrestApps.OrchardCore.Workforce.ContactCenter/Services/Forecasting/ForecastEngine.cs) |
| Within the day | The daily total is split by each weekday's average share per 15 minutes over the same weeks. | the same file |
| Handle time | The mean of the same weekday and time, with 10% trimmed at each end when there are ten or more values; otherwise the overall average. | the same file |
| Special days | A `ForecastEvent` multiplies its days' forecast, once or every year on the same dates, for some groups or all. Past special days stay in the history unchanged. | [ForecastingModels.cs](../../../src/Modules/CrestApps.OrchardCore.Workforce.ContactCenter/Models/ForecastingModels.cs) |
| Backtest and choice | One split: the last two weeks are held out, the error is measured on daily totals (MAPE and WAPE), and *Auto* takes Holt-Winters only when its WAPE is lower. | `ForecastEngine.Backtest`, `ChooseModel` |
| Horizon | 1 to 93 days. A forecast is a draft, then active, then superseded; it can be adjusted by a percentage. | `ForecastService` |

There is no range around the forecast, no yearly season, no registered model seam (the plan's `IForecastModel` was not built), and no accuracy by half hour.

### 2.2 Staffing

| Part | What it does | Where |
|---|---|---|
| Erlang C and A | Each 15 minutes on its own: the fewest agents that meet the service level, the average speed of answer or both, under the highest occupancy (default 85%). Erlang C comes from the stable Erlang B recursion. With a patience, waiting and abandonment come from the Erlang A chain, and answer times are approximated by Erlang C on the answered load. | [ErlangCalculator.cs](../../../src/Modules/CrestApps.OrchardCore.Workforce.ContactCenter/Services/Forecasting/ErlangCalculator.cs) |
| Concurrency | The handle time is divided by the contacts an agent handles at once. | `ErlangCalculator.Staff` |
| Shrinkage | One percentage per planning group (default 30). Agents to schedule are agents needed divided by one minus the shrinkage, rounded up. The hint defines it as breaks, meetings and absence. | `ForecastService.Staff`, [PlanningGroupStaffing.Edit.cshtml](../../../src/Modules/CrestApps.OrchardCore.Workforce.ContactCenter/Views/PlanningGroupStaffing.Edit.cshtml) |
| Several skills | Each planning group is staffed alone and belongs to one team. Its active forecast becomes a coverage requirement of that team *without a skill*. | `ForecastService.WriteCoverageAsync` |
| Capacity plans | Up to 78 weeks: work, growth, attrition, hiring classes. | [CapacityPlanner.cs](../../../src/Modules/CrestApps.OrchardCore.Workforce.ContactCenter/Services/Forecasting/CapacityPlanner.cs) |

### 2.3 Shift planning and the solvers

| Part | What it does | Where |
|---|---|---|
| Problem | Demand per skill and interval (minimum, target, maximum), workers, templates and fixed shifts. Default interval 30 minutes, time limit 30 seconds (at most 300), seed 1. | [ShiftScheduleProblem.cs](../../../src/Abstractions/CrestApps.OrchardCore.Workforce.Abstractions/Services/ShiftScheduleProblem.cs), [ScheduleAutoScheduler.cs](../../../src/Core/CrestApps.OrchardCore.Workforce.Core/Services/ScheduleAutoScheduler.cs) |
| Built-in solver | Greedy fill of the interval furthest below its need, then a local search that removes, retimes or hands over shifts. It has no native dependency. | [DefaultShiftScheduleSolver.cs](../../../src/Core/CrestApps.OrchardCore.Workforce.Core/Services/DefaultShiftScheduleSolver.cs) |
| OR-Tools solver | CP-SAT with one yes-or-no variable per worker, day and template. Hard limits: one shift a day, template skills, availability, rest, weekly and daily hours, days in a row. Objective, maximized: +100 for each person up to the minimum, +30 up to the target, −40 over a maximum, −15 for each hour under a weekly minimum, −1 for each paid interval, +5 for a shift inside a preferred window. Starts from the built-in answer, uses up to eight threads, and keeps the built-in answer when it covers more. | [OrToolsShiftScheduleSolver.cs](../../../src/Modules/CrestApps.OrchardCore.OrTools/Services/OrToolsShiftScheduleSolver.cs) |
| Skills in the solver | A worker counts for "everyone" and, at the same time, for every skill they hold. Proficiency isn't used. A skill counts only when held on the first and the last day of the period. | the same file, `ScheduleAutoScheduler.ToWorkerAsync` |
| Breaks | At the template's fixed offsets. No start flexibility and no placement window. | [ShiftTemplate.cs](../../../src/Abstractions/CrestApps.OrchardCore.Workforce.Abstractions/Models/ShiftTemplate.cs), [ShiftTemplateSegment.cs](../../../src/Abstractions/CrestApps.OrchardCore.Workforce.Abstractions/Models/ShiftTemplateSegment.cs) |
| Preferences and fairness | Weekly windows marked preferred, available or unavailable. The built-in solver also spreads load a little; the OR-Tools model has no fairness term. | the two solvers |
| Labor rules | 15 rules, checked by an evaluator when a planner edits, publishes, reassigns or approves a claim. Four of them (rest, days in a row, hours a week, hours a day) become solver limits. | [LaborRules](../../../src/Core/CrestApps.OrchardCore.Workforce.Core/Services/LaborRules), [RuleSetWorkerScheduleLimitsProvider.cs](../../../src/Core/CrestApps.OrchardCore.Workforce.Core/Services/RuleSetWorkerScheduleLimitsProvider.cs) |
| Running it | **Auto-schedule** runs inside the web request, adds shifts to the draft and stores the scores (`ScheduleSolverRun`). It never removes or changes a shift already there. | [SchedulesController.cs](../../../src/Modules/CrestApps.OrchardCore.Workforce/Controllers/SchedulesController.cs), [ScheduleSolverRun.cs](../../../src/Abstractions/CrestApps.OrchardCore.Workforce.Abstractions/Models/ScheduleSolverRun.cs) |
| Scenarios | The `ScheduleScenario` record exists, but a period is only ever given one, and there is no side-by-side comparison. | [ScheduleScenario.cs](../../../src/Abstractions/CrestApps.OrchardCore.Workforce.Abstractions/Models/ScheduleScenario.cs), [ISchedulePlanningService.cs](../../../src/Abstractions/CrestApps.OrchardCore.Workforce.Abstractions/Services/ISchedulePlanningService.cs) |
| Pay | Hourly rates with dates per person, and daily, weekly and seventh-day overtime in the time clock policy. The solvers read neither. | [StaffPayRates.cs](../../../src/Abstractions/CrestApps.OrchardCore.Staff.Abstractions/Models/StaffPayRates.cs), [TimeClockPolicy.cs](../../../src/Abstractions/CrestApps.OrchardCore.Workforce.Abstractions/Models/TimeClockPolicy.cs) |

### 2.4 Intraday and adherence

- The intraday page shows forecast, actual, needed, scheduled and available per 15 minutes. A reforecast scales the rest of the day by half of the difference so far, between 0.25 and 4 ([IntradayService.cs](../../../src/Modules/CrestApps.OrchardCore.Workforce.ContactCenter/Services/Intraday/IntradayService.cs), [IntradayCalculator.cs](../../../src/Modules/CrestApps.OrchardCore.Workforce.ContactCenter/Services/Intraday/IntradayCalculator.cs)).
- Planners post voluntary overtime or time off by hand; agents take it first come, first served, at the start or end of a shift. Break moves are not suggested.
- Adherence compares published shifts with agent states and saves each day with its segments ([AdherenceCalculator.cs](../../../src/Modules/CrestApps.OrchardCore.Workforce.ContactCenter/Services/AdherenceCalculator.cs), [AdherenceService.cs](../../../src/Modules/CrestApps.OrchardCore.Workforce.ContactCenter/Services/AdherenceService.cs)). It is a source for the real absence and late-start shares.

### 2.5 How routing works, which the simulator must copy

| Step | Rule | Where |
|---|---|---|
| A contact waits | One queue at a time. The next contact is the one with the highest effective priority, then the oldest. With aging on, priority rises one step for each full threshold waited beyond the first. When nobody can take that contact, the ones behind it in the same queue wait too. | [QueueItemPrioritizer.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/QueueItemPrioritizer.cs), [RoutableQueueHead.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/RoutableQueueHead.cs) |
| Who may take it | Available, entitled to and signed in to the queue, with a live session and, where the voice provider can tell, an open phone, below capacity, and holding every required skill at its minimum proficiency (1 to 5, default 3). A requirement can be dropped after the contact has waited a set time. | [AgentRoutingEligibility.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/AgentRoutingEligibility.cs), [RequiredSkillsRoutingStrategy.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/RequiredSkillsRoutingStrategy.cs), [SkillMatching.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/SkillMatching.cs) |
| Who gets it | The highest total of: sticky agent (+1000), each skill met (+10, and +1 for each level above the minimum), and a rank by longest idle (default), round robin or least busy. The rank is worth the number of eligible agents for the first in line, so in a large group it can outweigh skill points. | [StickyAgentRoutingStrategy.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/StickyAgentRoutingStrategy.cs), [PreferredSkillsRoutingStrategy.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/PreferredSkillsRoutingStrategy.cs), [LongestIdleRoutingStrategy.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/LongestIdleRoutingStrategy.cs), [ActivityRoutingService.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ActivityRoutingService.cs) |
| An agent becomes free | First a queue is chosen among those the agent serves, by the first contact of each: lowest membership priority number, then effective priority, then oldest. (That first contact is found by stored priority, without aging.) Then that queue's next contact is routed in the usual way, so another free agent may get it. A queue that gives this agent nothing is skipped and the next best one is tried. A membership delay, which makes the agent a backup, is applied in this step only, not when a contact arrives. | [AgentWorkSelector.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/AgentWorkSelector.cs), [QueuedVoiceWorkOfferService.cs](../../../src/Modules/CrestApps.OrchardCore.ContactCenter/Services/QueuedVoiceWorkOfferService.cs), [AgentQueueMembership.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Models/AgentQueueMembership.cs) |
| Overflow | Ordered target queues, each after a number of seconds in the current queue; the furthest due target first; never back to a queue already visited. A timer per waiting contact fires when the move is due, so there is no polling delay to copy. Priority and skill relaxation keep counting from the first queue. | [OverflowScheduler.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/OverflowScheduler.cs), [QueueWaitDeadlineEnforcer.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/QueueWaitDeadlineEnforcer.cs) |
| Limits | A queue can have a longest wait and a largest size; past either, the contact goes to voicemail or to an overflow queue. A closed queue assigns nothing. | [QueueLimitService.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/QueueLimitService.cs) |
| Offers | The agent is reserved while the phone rings (default 30 seconds). A contact an agent declined or transferred away goes to others first. | [ActivityAssignmentService.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ActivityAssignmentService.cs), [RepeatOfferRouting.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/RepeatOfferRouting.cs) |
| Voice concurrency | An agent already on a voice call is offered nothing more, so voice is one at a time whatever the capacity number says. | [AgentAvailabilityService.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/AgentAvailabilityService.cs) |
| Chat and messages | A different router: the least loaded agent entitled to the queue who is available for messages, holds the required skill tags (no proficiency) and is below their own limit. A live call counts as a set number of conversations. | [LeastLoadedMessagingRoutingStrategy.cs](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Core/Services/Routing/LeastLoadedMessagingRoutingStrategy.cs), [MessagingAgentCapacity.cs](../../../src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Core/Services/Routing/MessagingAgentCapacity.cs) |

The routing chapter's A1 (work chosen across queues) and A2 (proficiency and relaxation) are described as gaps in [production-readiness-routing.md](../contact-center/production-readiness-routing.md), but the code above has both. Read the code, not that chapter.

### 2.6 Interval statistics

[QueueIntervalStatistic.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/IntervalStatistics/QueueIntervalStatistic.cs) keeps, per queue, channel and 15 minutes: offered, answered, handled, abandoned, short abandons, voicemail, callbacks, transfers, service level counts at the queue's own threshold, and *sums* of wait, talk and wrap-up. [AgentIntervalStatistic.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/IntervalStatistics/AgentIntervalStatistic.cs) keeps seconds per state and work per queue. Days are UTC days, each marked final or not. They are kept for 760 days, and 400 are computed when the feature is first turned on ([IntervalStatisticsOptions.cs](../../../src/Core/CrestApps.OrchardCore.ContactCenter.Core/IntervalStatistics/IntervalStatisticsOptions.cs)).

### 2.7 Tests, benchmarks and earlier decisions

- Unit tests cover the engines on small cases: [ForecastEngineTests.cs](../../../tests/CrestApps.OrchardCore.Tests/Workforce/ContactCenter/ForecastEngineTests.cs), [ErlangCalculatorTests.cs](../../../tests/CrestApps.OrchardCore.Tests/Workforce/ContactCenter/ErlangCalculatorTests.cs), [ShiftScheduleSolverTests.cs](../../../tests/CrestApps.OrchardCore.Tests/Workforce/ShiftScheduleSolverTests.cs), [OrToolsSolverTests.cs](../../../tests/CrestApps.OrchardCore.Tests/OrTools/OrToolsSolverTests.cs) and [AutoScheduleTests.cs](../../../tests/CrestApps.OrchardCore.Tests/Workforce/AutoScheduleTests.cs). The largest solver problem has twelve workers and four templates.
- [CrestApps.OrchardCore.Benchmarks](../../../tests/CrestApps.OrchardCore.Benchmarks) has one string-building benchmark and nothing on scheduling.
- The workforce plan's section 23 put multi-skill simulation out of scope for version 1. The maintainer's decision for this project replaces that line; 12-P2-12 updates it. Its other decisions stand: optimizers behind seams with a built-in solver that always works (WD5), statistical models plus a seam that needs no AI (WD11), only published shifts are calendar events (WD13), no legal presets (WD10).
- #1706 turns background tasks into Orchard Core jobs, including the interval statistics and adherence ones. #1319 adds a publish check for changes to published shifts. #1558 adds Resource Planning, which plans hours of project and ticket demand and leaves shift rostering to Workforce.

## 3. Gaps

| # | Gap | Evidence |
|---|---|---|
| G1 | **Much of a changing forecast's demand, 30% to 88% in the run, is lost on its way to the scheduler and the planner board** *(run on a build of `main`)*. A forecast writes one coverage row per run of equal 15-minute needs. The auto-scheduler (`AutoScheduleOptions` default, which neither caller changes) and the board work in half hours and count a row only when it covers the whole half hour. So a half hour gets nothing from a forecast exactly when its two quarter hours differ in agents needed or to schedule, zero included; other requirements still count. Measured for a smooth 12-hour day: of 131 agent hours wanted at a peak need of 10 agents, 92 arrive (70%); of 302 at a peak of 25, 91 (30%); of 686.5 at a peak of 59, 85 (12%, two of 24 half hours). A day with exactly equal needs loses nothing, but ordinary noise in the history is enough: around a flat 20 and 60 contacts, 71% and 62% was lost (section 12). The built-in solver then plans too few shifts (100 instead of 105, 175 instead of 235, 425 instead of 525 a week), leaves 25, 40 and 25 of the week's 240 open quarter hours under the minimum, and still reports 99.5% to 100% coverage, because it measures against what is left. Fixing this *adds* paid hours. The intraday page asks for 15 minutes and is right. | `ForecastService.Rows`, `ScheduleAutoScheduler.BuildDemandAsync`, `DefaultCoverageService.ComputeAsync` in [DefaultCoverageService.cs](../../../src/Core/CrestApps.OrchardCore.Workforce.Core/Services/DefaultCoverageService.cs), and the 30-minute constants in `SchedulesController` and `ShiftScheduleToolSupport`; the run is described in section 12 |
| G2 | **Breaks are counted twice when they are in the shifts.** Shrinkage is defined as including breaks, and the solver takes the template's breaks off coverage as well. | 2.2 and `ScheduleAutoScheduler.IsAway` |
| G3 | **A day still in progress is treated as a whole day.** A forecast that starts tomorrow or later reads up to the day before its first day, today included, and weighted history gives that partial day the largest weight. Days whose statistics were never computed look like days without work. | `ForecastService.CreateAsync`; `IIntervalStatisticsReader.GetDaysAsync` exists for this and isn't used |
| G4 | **The history shrinks as the lead time grows.** The window is counted back from the first forecast day, so with the default 8 weeks a forecast made 4 weeks ahead rests on 4 weeks. However long the history, no model has a yearly pattern. | `ForecastService.CreateAsync` |
| G5 | **The backtest measures the wrong thing.** One split, daily totals only, one to two weeks ahead, no half-hour error, no bias, and special days in the past neither cleaned nor applied. | `ForecastEngine.Backtest` |
| G6 | **No uncertainty.** Staffing uses the mean as if it were certain. Published call center data varies more from day to day than a Poisson process with known rates allows (Avramidis, Deslauriers and L'Ecuyer 2004). | 2.1 |
| G7 | **Multi-skilled agents are misjudged in both directions.** Planning groups are staffed as if they shared nobody, which asks for too many people. Where requirements name skills, one person counts for all their skills at the same moment, which accepts too few. | `Grid.Qualifies` in `OrToolsShiftScheduleSolver`; 2.2 |
| G8 | **Service goals and measured service can use different thresholds.** A planning group's goal defaults to 20 seconds, while the statistics count answers within the queue's own threshold (default 120), and only that count is stored. | `PlanningGroup.ServiceLevelSeconds`, `ActivityQueue.SlaThresholdSeconds`, `QueueIntervalStatistic.ServiceLevelThresholdSeconds` |
| G9 | **Demand is recorded where routing took it.** An interaction carries one queue, updated when an offer is made from another, so an overflowed contact can count as demand of the queue that rescued it. The interaction has a queue history list, but nothing in `src` writes to it; the path is only in the queue events. | `QueueIntervalStatistic`; `ActivityQueueService` moves the item; `VoiceQueueOfferService` sets the interaction's queue at the offer |
| G10 | **The statistics hold sums, not shapes.** There is no distribution of handle time, waiting or patience, so a simulator can't be fed or checked from them. | 2.6 |
| G11 | **The solver doesn't know approved time off**, and only four of the fifteen labor rules reach it as limits. A proposed shift that breaks another rule is found only later, when the draft is checked. | `ScheduleAutoScheduler`, `RuleSetWorkerScheduleLimitsProvider` |
| G12 | **No cost and no choice about breaks, starts, split shifts or overtime** in the model. Paid time is a tie-breaker of weight 1. | 2.3 |
| G13 | **The approach doesn't scale to a large center.** The built-in solver runs first within the same time limit, and what is left (at least one second) goes to OR-Tools. The rest rule rescans every choice made so far for every choice: *(calculated)* about 10 billion checks for 500 workers, 28 days and 10 templates, before solving starts. | `OrToolsShiftScheduleSolver.SolveAsync`, `Model.Build` |
| G14 | **No optimality gap, no explanation, no comparison.** A run says how much is covered, not how far it is from the best, why something can't be covered, or how it compares with the current plan. | `ShiftScheduleProposal`, `ScheduleSolverRun` |
| G15 | **Intraday tools are manual and rough.** One factor for the rest of the day, applied again each time the reforecast is run; no predicted service; no suggested offers or break moves. | 2.4, `IntradayCalculator.ReforecastFactor`, `ForecastService.ScaleAsync` |
| G16 | **Nothing measures any of this.** There is no benchmark, no held-back data and no agreed definition of a saving. | 2.7 |

## 4. Definition of complete

Numbers marked *target* are goals chosen for this plan. P0 may show that one is set wrongly; changing it needs the maintainer's agreement and a line in section 11, never a quiet edit.

| # | Criterion | How it is checked, and by whom |
|---|---|---|
| A1 | The baseline runs with one command and gives the same result file twice from the same seed, solver settings and machine type. | `tests/CrestApps.OrchardCore.Workforce.Benchmarks` in reproducible mode; the reviewer runs it twice and compares hashes. |
| A2 | The demand the solver and the board see equals the forecast's demand at 15, 30 and 60 minutes: none lost, and a longer interval takes the highest need inside it. | Unit test over random forecasts, which fails on `main`; at 15 minutes the sum of agent time matches exactly. |
| A3 | The simulator agrees with known formulas: service level, waiting probability and abandonment against Erlang C and exact Erlang A, on a grid of 60 or more cases, each run until its 95% interval is at most ±0.5 points. No case differs by more than 1.5 points, and the whole grid passes one combined test at the 1% level (Holm correction, so that many cases don't cause false alarms). | 12-P0-8, in continuous integration with fixed seeds on a reduced grid and nightly on the full one. |
| A4 | The fast simulator makes the same choice as the real router: zero differences in 1,000,000 random states, covering every rule of 2.5; and the same order of assignments as the real assignment and offer services in 200 short scenarios. | 12-P2-3; 50,000 states on every pull request, the full number nightly. |
| A5 | The simulator predicts a real tenant's service over at least 20 held-back days (*target*). Planning groups with 300 or more contacts a day: average error of the daily service level at most 5 points. Smaller groups: the real day falls inside the simulator's 90% range on at least 80% of days, because with 50 contacts chance alone moves a day by about 6 points. | 12-P2-10 at a tenant that gave permission. |
| A6 | Forecasts improve: half-hour WAPE 1 to 5 weeks ahead at least 10% lower, relative to B1, averaged over the sealed series; no series more than 5% worse; MASE below 1 on average; the 80% range contains 75% to 85% of half hours (*targets*). | Sealed runner (S4), at the P1 exit. Reported with pinball loss at 10, 50 and 90%, and bias. |
| A7 | Paid hours fall by at least 5% on average against B1 at the same service, by the method of 1.2, with the lower end of the 95% interval above zero, over at least 8 centers with headroom of 5% or more and 8 held-back weeks each. The average over all centers stands next to it. | Sealed runner with the reference simulator and seeds the builders never saw, at the P3 exit. |
| A8 | No proposal breaks a hard limit or a rule set to Block: zero violations across every benchmark instance and 10,000 generated problems. | An independent checker (12-P0-12) and the product's own `ILaborRuleEvaluator`; both must say zero. |
| A9 | On public rostering instances, solutions pass the checker and average within 5% of the best published value in 10 minutes (*target*, to confirm once those values are in hand). Not applicable when the terms of those sets don't allow the use. | Rostering runner of 12-P0-12, at the P3 exit. |
| A10 | Speed (*targets*) on 8 virtual cores and 32 GB: 500 agents, 20 skills and 4 weeks proposed within 30 minutes with memory under 8 GB; one day re-optimized within 60 seconds; 50 agents and 2 weeks within 2 minutes; the site's other requests don't slow by more than 10% at the 95th percentile during a run. | Benchmark project on that machine size, published with the results. Reasoning in 5.7. |
| A11 | A proposal shows its paid hours, cost, predicted service, the solver's gap, the proven lower bound and, for each half hour it can't cover, the reason. | Unit tests and the Playwright journey of 12-P4-3. |
| A12 | Nothing is published by this work: a test lists every caller of the publish methods and fails on any besides today's two, the schedule page and the existing publish tool of the assistant, which both act for a signed-in person. Accepting a proposal changes only the draft. | Architecture test, 12-P4-4. |
| A13 | Fair by construction: the problem given to a solver holds only the fields on an approved list, and changing a worker's name, birth date (when no age rule applies), pay grade or employee number changes nothing in the result. | Architecture test and property test, 12-P3-11. |
| A14 | With the new features off, forecasts, coverage and schedules match recorded results made after the P0 fixes. | Recorded results in the unit tests. |
| A15 | A tenant trial is finished and written up with the method of 12-P6-2: hours, service, overtime, broken rules, and what planners and agents said. | A person (section 9). Without it, the docs say "measured in simulation" and give no real-use figure. |

## 5. Design and where the code goes

### 5.1 Decisions

| # | Decision | Why, and what was rejected |
|---|---|---|
| D1 | **Fix the pipeline and build the judge first.** | G1 hides work and so lowers hours, G2 raises them. With both open, neither a gain nor a loss means anything. |
| D2 | **Compare with B1, the corrected system, and report B0 beside it.** | A difference from a defect says nothing about optimization, in either direction. |
| D3 | **A small forecasting library of its own**, `CrestApps.OrchardCore.Forecasting.Core`: numbers with a calendar in, forecasts and accuracy out. It has no module and no contact center types. | `AGENTS.md` asks for a split when a concept can serve more than one consumer; stock demand, ticket volumes and project capacity are likely next. Rejected: leaving it in the module, where no other project may use it. |
| D4 | **Simulation and staffing go to `CrestApps.OrchardCore.Workforce.ContactCenter.Core`** (new), which references `ContactCenter.Core` for the real routing policy. | A module can't share types. Contact Center must not reference Workforce, and this keeps that rule. |
| D5 | **Two simulators, one policy.** A *reference* simulator calls the real routing classes; a *fast* one keeps its state in arrays and calls the same pure policy functions the router calls (12-P2-1). A differential test holds both equal to the real services (A4), and only the reference one judges results. | The real router writes a reason text for every candidate, which costs too much for millions of decisions. A single hand-written copy would drift from the router without anyone noticing. Part of the policy, the order in which a free agent's queues are tried, sits in a module class that a library can't call, so 12-P2-1 moves that rule into `ContactCenter.Core`. |
| D6 | **Schedule in steps with feedback**: how many people of each skill mix start when, then who, then when they take breaks, then simulate and correct. | One model with every worker, start and break doesn't fit the time limit for 500 people. Small teams use the single model, which also measures what the steps cost in quality. |
| D7 | **Extend `IShiftScheduleSolver`'s problem, never fork it.** New parts are optional and general (weighted coverage, cost, break windows, current shifts), without contact center words. | Reuse ladder step 3. Clinics and shops get flexible breaks and costs too, and both existing solvers keep working. |
| D8 | **No new native dependency in the main modules.** Models are written in C#. OR-Tools stays an add-on. Gradient boosting is not planned (Q11). | WD5. `Microsoft.ML.LightGbm` depends on the native `LightGBM` package (MIT). Its version 4.7.0 has files for Windows, Linux and macOS on x64 only, so it can't run on Linux Arm64, where OR-Tools does. |
| D9 | **Individual speed and quality are not inputs.** Handle times are averages per queue and skill mix. | Otherwise the best shifts would drift to the fastest people, and scheduling would become performance monitoring. |
| D10 | **Paid hours and cost are reported apart, and hours lead.** The solver prices minutes by kind (regular, overtime, change), the same for everybody. A person's own pay rate only turns the finished schedule into a cost, for planners who may see pay. | The goal is hours, and pay rates are sensitive. With rates in the solver, cheaper people would get the hours. |
| D11 | **Say "proven" only for proven bounds.** The solver's gap refers to the model it was given. The lower bound shown to planners uses only constraints that hold for any routing (5.5). | Service levels from simulation aren't concave everywhere, so cuts learned from it are estimates. |

### 5.2 Owners and new pieces

| Concept | Owner | What changes | Ladder step |
|---|---|---|---|
| Interval demand, waits, handle times | Contact Center interval statistics | Demand by first queue and histograms, as added fields | 3 |
| Forecasting of a series | New `Forecasting.Core` library | Models, backtest, ranges, reconciliation | 4 (extract) |
| Holidays, closures, opening hours | [Business Hours](../../../src/Abstractions/CrestApps.OrchardCore.BusinessHours.Abstractions/Services/IOpenHoursService.cs) | Used through `IOpenHoursService`; no other holiday list | 1 |
| Planning groups, forecasts, events, intraday | `Workforce.ContactCenter` module | Extended | 2 |
| Routing choices | `ContactCenter.Core` | The policy made callable as pure functions (`RoutingPolicy`), used by the router and the simulator; behavior unchanged | 3 |
| Simulation, multi-skill staffing | New `Workforce.ContactCenter.Core` | `ContactCenterSimulator`, `StaffingSearch`, `StaffingPool` | new, private to this domain |
| Shift problem, templates, rules, scenarios | `Workforce.Abstractions`, `Workforce.Core`, `Workforce` module | Extended | 3 |
| CP-SAT models | `OrTools` module | New planner beside the present solver | 2 |
| Skills | Skills | Read with proficiency and dates | 1 |
| Pay rates, overtime | Staff, Workforce time clock policy | Read only | 1 |
| Approval of a proposal | Workforce scenarios and publishing | The planner's acceptance is a recorded decision. The Approvals module isn't added unless a site asks for a second person (Q7). | 1 |

New feature: **Workforce Schedule Optimization** (`CrestApps.OrchardCore.Workforce.Optimization`) in the `Workforce.ContactCenter` module. It depends on Workforce Forecasting and Workforce Shift Planning. Without OR-Tools it uses the built-in solver and says so.

### 5.3 Records and settings

| Record or setting | Fields (short) | Notes |
|---|---|---|
| `QueueIntervalStatistic` (added) | `FirstOffered`, `HandleHistogram`, `AnswerWaitHistogram`, `AbandonWaitHistogram` (fixed bucket edges) | Added fields, empty on old days. **Don't raise `IntervalStatisticsConstants.Version` for this.** A raised version recomputes days, and a day whose interactions were already removed by retention would come back empty. |
| `StaffingPool` (catalog record) | Name, planning groups, teams, risk level, smallest presence per planning group, seed | The queues and people solved together. A group with no pool behaves as today. |
| `SkillProfile` (computed) | Queue memberships with priority and delay, skill levels, capacities, number of agents | Agents who are the same to the router form one profile. Never stored per person. |
| `StaffingPlan` | Pool, forecast ids, period, intervals with agents per profile, predicted service with its interval, simulator version, inputs hash | The record section 11.2 of the workforce plan named and never got. |
| `ShiftTemplate` (added) | `StartFlexMinutes`, `StartStepMinutes` | The flexibility named in section 6.1 of the workforce plan. |
| `ShiftTemplateSegment` (added) | `EarliestOffsetMinutes`, `LatestOffsetMinutes` | Equal to the offset, or empty, means fixed as today. |
| `ShiftScheduleProblem` (added) | Worker group, weighted coverage constraints, price per kind of minute, break windows, current shifts with a change price, preference and fairness weights | All optional. |
| `ScheduleOptimizationRun` | Pool, periods, scenario per team, base plan, status, solver, seed, limits, objective parts, gap, bound, predicted service, warnings | One proposal can span several teams' periods. Not named "proposal": `ShiftScheduleProposal` is the solver's answer, and the Proposals module owns proposals to customers. |
| `ScheduleOptimizationDecision` (append only) | Run, actor, time, accepted and refused parts, reason, service predicted after the partial acceptance | The audit trail, besides `ScheduleChange` at publish. |
| `WorkforceStaffSettings` (added) | Preferred shift start, length and days off, wish for more or fewer hours | Entered by the worker in My Work or by a manager. |

Every new setting and catalog record ships a recipe step, deployment step and schema, as `AGENTS.md` requires.

### 5.4 Forecasting

- **Hierarchy.** Pool, planning group, queue; and week, day, half hour, quarter hour. Each level is forecast where it has enough data, then reconciled so the parts add up to the totals. Weights come from each level's own backtest error (weighted least squares on the diagonal), which needs no large covariance estimate.
- **Model pool.** Seasonal naive (the yardstick for MASE); weighted history and fixed Holt-Winters as today; damped exponential smoothing, additive and multiplicative, with its parameters tuned; a Poisson-type regression with weekday, trend, yearly terms, days around holidays, pay days and events; and the median of the best three. Yearly terms only join with at least 13 months of history.
- **Within the day.** Weekday curves pulled toward a common curve when data is thin, and curves that follow recent change.
- **Cleaning.** Outages, closures and special days are marked and replaced for level and season, and used to learn their own effect. The planner sees which days were set aside and can change that.
- **Choice.** A rolling backtest with at least six origins and the real lead time, scored on half hours; the weighted history wins ties, so a short or noisy history stays simple.
- **Ranges.** A daily "busyness" factor and a within-day factor over Poisson counts, estimated from backtest errors per lead time. Staffing and simulation draw from them. The page shows the 80% range.
- **Handle time.** Level and weekday-by-time pattern per queue, with the distribution from the histograms, and longer times for new agents only as a group average (D9).
- **Short history.** Under 8 weeks: seasonal naive or weighted history only. Under 2 weeks: the planner enters the volume and picks a group to borrow the shape from; the forecast is marked "not measured".
- **Why in C#.** These models are small linear algebra and recursions over a few thousand numbers. A dependency adds more risk than code saved. If more matrix work is needed, `MathNet.Numerics` (MIT, managed code only) is an option.

### 5.5 Staffing several skills at once

1. **Group agents into profiles** and compute, for each interval, a workload per queue from the forecast.
2. **Proven lower bound.** For every set of queues in a pool, the agents able to serve any of them must cover those queues' answered workload. The work must be done whoever does it, so this holds for any routing over a whole day of work, not half hour by half hour, because a contact arriving late in a half hour is served in the next. Required presence and contracted hours are floors on top of it. The result is the bound behind the headroom.
3. **Starting point.** Erlang per set of queues, never below the bound.
4. **Simulate** each day with the whole pool, common random numbers and the uncertainty of 5.4.
5. **Learn a constraint** where a queue misses its goal: by how much one more agent of each profile would raise its service, from paired runs. Add it to the shift model as a weighted coverage constraint. This follows the published cutting-plane line of work (Atlason et al. 2004; Cezik and L'Ecuyer 2008; Avramidis et al. 2010). The last authors report that solving staffing first and shifts afterwards sometimes ends far from the best, which is why the two are joined here.
6. **Repeat** until every goal is met with a margin or time runs out, then try removing hours one at a time. The planning groups' highest occupancy is a limit throughout, as in today's staffing.
7. **Confirm** with fresh seeds and more runs in the reference simulator. A plan that only met its goal on the seeds it was built with is rejected.

Surrogate models that predict service from staffing without simulating may speed up step 5 later. They are never used for step 7.

### 5.6 Shifts, people and breaks

- **Step A, shapes.** Whole numbers per profile, day, start time and length. Coverage constraints from 5.5, the days and hours each contract allows, and the price of an hour. It also gives a bound on paid hours for the given constraints.
- **Step B, people.** Named workers take the shapes within availability, time off, rest, rules and skills on each date. Preferences, fairness and few changes to the current plan are weighted goals, solved a group of workers or weeks at a time and improved in rounds. A shape nobody can take goes back to step A with the reason.
- **Step C, breaks.** Breaks and meals move inside their windows, for all shifts of a day together, to where predicted service suffers least.
- **Overtime and split shifts** are allowed only when the site turns them on, per worker, priced from the time clock policy, and never above the rules.
- **Labor rules** are compiled into constraints from the same `LaborRuleInstance` records the evaluator reads. A rule without a compiled form, such as one another module registered, is checked afterwards; its violations are removed and the step runs again. The evaluator always has the last word.
- **Stability.** Shifts already published inside the notice period are fixed unless the planner releases them. Any other change has a price, so a small gain never reshuffles everyone.
- **Warm start.** The current plan first, then last period's plan, then the built-in solver, which gets its own short limit instead of the whole one.
- **Explaining.** The planner sees the smallest set of things that together make coverage impossible ("Tuesday 18:00, Spanish: 3 needed, 2 people hold the skill, 1 has time off"). It is found by relaxing groups of constraints one at a time, starting from the solver's own hint (`SufficientAssumptionsForInfeasibility` exists in the 9.15 .NET assembly).

### 5.7 Why the speed targets are plausible, and what they need

- 500 agents at 70% present, an 8-hour shift, 80% occupancy and 300 seconds each handle about 27,000 contacts a day. A day simulated in 0.25 seconds on one core is about 100,000 contacts a second, the target for 12-P2-2.
- 50 rounds of 28 days and 20 runs are 28,000 day simulations, or about 15 minutes on 8 cores. That leaves about 15 minutes for the shift steps. Only days that changed are simulated again, which should cut it further.
- That count leaves out the paired runs of 5.5 step 5. One more agent for each of 30 profiles in each of 24 open half hours is 720 extra runs per day and round. Unless only the missed half hours, the profiles that can serve them and a window of the day are simulated, the 30 minutes of A10 is not reachable. It is unproven until 12-P2-6 measures it.
- Naming every worker, day, start and length at once would be 500 × 28 × 40, or 560,000 yes-or-no choices. Step A has about 30 profiles × 28 × 40, or 34,000 whole numbers. That is why D6 splits the work.
- These are targets with their arithmetic shown, not measurements. 12-P0-13 and 12-P3-6 replace them with measurements.

### 5.8 Running it safely

- Runs are jobs with progress and cancel. This waits for #1706, so no new background task is written that would be converted later.
- `WorkforceOptimizationOptions`: threads (default half the cores, at most 8), one run at a time per tenant and one per server, a memory ceiling, and a time budget. A run works on a snapshot and holds no database connection while it computes.
- A run that is cancelled, times out or crashes leaves the draft untouched.

### 5.9 People, law and privacy

- **The planner decides.** The proposal is advice with its reasons. The page doesn't preselect "accept all", and refusing takes no reason. The UK regulator's guidance on automated decisions says that human involvement has to be active and able to change the outcome, not a formality.
- **Notice laws.** Some places require schedules 14 days ahead and pay for late changes (Oregon and Seattle are examples in secondary sources). The search found no statement that these laws cover contact centers. The product holds the limits as labor rules the site sets; it never says that a schedule is legal.
- **EU AI Act.** Secondary sources say that AI used for task allocation at work is high risk, with obligations for stand-alone systems from 2 December 2027 after an amendment. Whether this optimizer is covered is a legal question (section 9). The records of 5.3 (inputs, version, decision, person) are kept either way.
- **Data.** A solver gets internal ids, never names. Birth dates go only to the age rule. The tenant export (12-P2-11) has no names, numbers, contents or customer data. Preferences and proposals join Workforce's personal data export and erasure, and runs are deleted after a set time.
- **Fairness.** Counts per person over 13 weeks of nights, weekends, late finishes, refused preferences and overtime, against contracted hours. The page shows the spread and the person furthest from the middle. Workers see their own numbers.

## 6. Work

Size: S up to about 500 changed lines, M up to 1,500, L up to 3,000, tests included. Every item that changes behavior updates the matching pages under [workforce-contact-center.md](../../../src/CrestApps.Docs/docs/modules/workforce-contact-center.md) or [workforce.md](../../../src/CrestApps.Docs/docs/modules/workforce.md).

### P0. Corrected baseline, judge and data

**Goal:** know what today's system does, fix what hides it, and own a fair way to judge every later claim. **Entry:** none. 12-P0-2 to 12-P0-5 are worth shipping even if nothing else in this plan is built.

- [ ] **12-P0-1 Accuracy measures and the measurement protocol** (size M; needs nothing)
  - Build: new library `src/Core/CrestApps.OrchardCore.Forecasting.Core` with `ForecastAccuracy` (WAPE, bias, MASE against the same half hour a week earlier, pinball loss, share of values inside a range), pure and without dependencies. `docs/engineering/workforce/scheduling-measurement.md` with section 1.2 in full: formulas, how the multiplier is chosen, both intervals, and the hold-back policy: at least 8 centers with headroom and 8 weeks each, other seeds, the later weeks of public data, half of the rostering instances, and at most one scored run per phase, each logged.
  - Checks: hand-computed values for ten short series, zero-volume intervals and one-point series included; on 2,000 generated comparisons where weeks of a center resemble each other and there is no real difference, the interval of 1.2 contains zero in at least 93%; the library passes `ProjectReferenceRulesTests`.
- [ ] **12-P0-2 Keep every quarter hour of demand** (size M; needs nothing)
  - Build: one shared conversion from coverage rows to intervals in `Workforce.Core`, used by `ScheduleAutoScheduler`, `DefaultCoverageService`, the board and the AI tools. Requirements are added up per 5 minutes first; a longer interval then takes the highest minimum and target inside it, and the lowest maximum that isn't under that target. The auto-scheduler uses 15 minutes when a forecast requirement is present. Both solvers weigh coverage per interval but preferences, weekly minimums and load per shift or hour, so coverage terms are weighted by interval length to keep that balance.
  - Checks: written first and failing on today's code: the smooth days of section 12 give demand in all 24 half hours (today 16, 6 and 2) and 128, 294.5 and 668.25 agent hours at 15 minutes. A2 over 1,000 random forecasts; manual requirements in whole half hours give the same result as before; a daylight-saving day in both directions. The changelog says that sites may see more hours proposed, and why.
- [ ] **12-P0-3 Forecast from whole days and the full history** (size M; needs nothing)
  - Build: `HistoryAsync` leaves out days that aren't final or were never computed (`GetDaysAsync`), counts the history window back from the last whole day, and tells the planner which days were missing. Statistics days are UTC days, so a team's local day counts only when every UTC day it touches is final. The backtest leaves out the same days.
  - Checks: a forecast made at 10:00 equals one made that night for the same range; a group with 8 weeks set and 4 weeks' lead still reads 8 weeks; a missing day is reported and not read as zero; a closed Sunday still is; a team at UTC−8 and one at UTC+10 each lose exactly the local days that aren't whole.
- [ ] **12-P0-4 Give the solver time off and the simple rules** (size M; needs nothing)
  - Build: approved time off as unavailable windows, through a contributor interface so the Time Off feature stays optional; limits from the shift length, days off per week and age rules in `IWorkerScheduleLimitsProvider`; skills checked per day instead of the first and last day.
  - Checks: a worker off on Wednesday afternoon gets no overlapping shift; a certificate ending mid-period stops the skill from that day; for each added rule, 500 random problems give proposals in which `ILaborRuleEvaluator` finds no violation of it.
- [ ] **12-P0-5 Count breaks once** (size M; needs nothing)
  - Build: `PlanningGroup.ScheduledTimeInShifts` ("Breaks and meetings are placed in the shifts") with its own smaller absence percentage. Existing groups keep today's behavior until someone changes them. The page shows both parts, and a notice appears when a team's templates hold breaks that don't count toward coverage while the setting is off. Recipe and deployment fields.
  - Checks: with 30% split into 6.25% breaks in the shift and the rest, the people scheduled equal the hand calculation; a group saved before the change gives the same numbers. Journey: planning group editor.
- [ ] **12-P0-6 Made-up contact centers with known truth** (size M; needs 12-P0-1)
  - Build: the console project `tests/CrestApps.OrchardCore.Workforce.Benchmarks` with a `Centers` folder: a seeded generator of queues, skills, agents, contracts, templates, opening hours, arrivals (yearly, weekly and daily pattern, holidays, extra variation, shocks), handle times and patience. Twelve open reference centers from 8 to 500 agents, among them ones where 5% is impossible.
  - Checks: the generated averages match their settings within 1% over 1,000 weeks; the same seed gives the same file.
- [ ] **12-P0-7 Reference simulator on the real routing classes** (size L; needs 12-P0-1)
  - Build: new `src/Core/CrestApps.OrchardCore.Workforce.ContactCenter.Core` with an event queue on a virtual clock and `ReferenceSimulator`, which calls `ActivityRoutingService` with its strategies, `QueueItemPrioritizer`, `OverflowScheduler` and `AgentWorkSelector` through in-memory stores. `AgentRoutingEligibility` is internal today and becomes public. The order of steps around those classes (a contact arrives, an agent becomes free, an offer ends) follows `ActivityAssignmentService` and `QueuedVoiceWorkOfferService`; 12-P2-3 compares it with them. It covers arrivals, ringing and answer delay, declines, talk, wrap-up, patience, breaks, absences, shift starts and ends, relaxation, overflow, longest wait and queue size. Voice only.
  - Checks: one hand-traced scenario for each rule in 2.5 with the exact expected order of assignments; the same seed gives the same event log; service is counted with the report's own rule.
- [ ] **12-P0-8 Check the simulator against formulas** (size M; needs 12-P0-7)
  - Build: a grid of single-skill cases (5 to 400 agents, 60% to 98% load, with and without patience), exact Erlang A answer times worked out from the chain for the test (the product's Erlang A approximates them, so it isn't the yardstick), and two limits: identical skills equal one queue; no shared skills equals separate queues.
  - Checks: A3. A deliberately wrong simulator (service times 2% too long) must fail the test.
- [ ] **12-P0-9 Baseline runner and its sealed entry point** (size L; needs 12-P0-6, 12-P0-8)
  - Build: the commands of the benchmark project that run forecast, staffing, solver and judge for each center and week, choose the multiplier on the earlier weeks, and write one JSON and one Markdown table. A first estimate of headroom per center: the workload bound of 5.5 step 2 with presence and contracts. Reproducible mode uses a fixed thread count with the solver's deterministic limits (exact parameter names to confirm in the OR-Tools parameter file). The entry point for S4: inputs mounted from outside, only scores as output.
  - Checks: A1. B0 is measured on a branch that adds 12-P0-1 and 12-P0-6 to 12-P0-8 to 159a3d2b, without 12-P0-2 to 12-P0-5; B1 is measured on `main` after those four. Both files are kept with the commit they came from. The sealed output shows no center, week or seed. A person or agent who builds nothing in this plan fills the sealed set by the policy of 12-P0-1.
- [ ] **12-P0-10 Register of public data and its terms** (size S; needs nothing)
  - Build: `docs/engineering/workforce/scheduling-data.md`: for each set below its source, period, terms, what is uncertain, whether it may be stored, and a download script that checks a hash. No data file is committed.
  - Checks: every row has a link and the date a person read the terms; the scripts refuse to run without an "I accept the terms" switch.

| Data | What it offers | Terms as found on 2026-12-28 | Use |
|---|---|---|---|
| Technion SEE Laboratory, "Anonymous Bank" (Israel, 1999) | Call by call, one file a month, with service types | "Free for use" in its documentation; asks users to tell the laboratory and to name the source | Arrivals, handle time, patience |
| Technion SEE Laboratory, "US Bank" (March 2001 to October 2003) | Call and agent records of a large center; a 2025 paper counts 47 agent groups by capability | The laboratory's page is reported to offer it for free use on the same two conditions, another description limits it to *academic* use: **uncertain for this project, ask first** | The best multi-skill test, if allowed |
| "bank_calls" in the R package `fpp3` (164 weekdays from March 2003) | 5-minute volumes | The package is GPL-3 (its `DESCRIPTION`); nothing separate is said about the data, which is credited to an author of a 2007 paper: **uncertain**. Never copied into this repository | Forecast check only |
| New York City "311 Call Center Inquiry" | Calls handled by agents, with date, time and topic | The city's general terms of use apply; the federal catalog lists no license: **uncertain**. Handled calls, not all offered; incomplete since March 2020 | Several topics over years |
| INRC-II nurse rostering competition | 14 sets, 30 to 120 nurses, 4 or 8 weeks, skills, a validator | No license found: **uncertain** | Rostering quality |
| Qu and Curtois multi-activity instances (schedulingbenchmarks.org) | 225 instances, 10 to 150 staff, 7 to 28 days, 1 to 19 activities | No license found; the site could not be opened: **uncertain** | The closest public match to shifts with skills |

- [ ] **12-P0-11 Readers for call data** (size M; needs 12-P0-10)
  - Build: readers that turn the permitted sets into the benchmark's own format, with time zones, holidays and known faults written down. Each set is split into an open part for builders and later weeks for the sealed set. Public data can be downloaded by anybody, so its sealed half only stops accidents, and results on it are reported apart from the sealed centers.
  - Checks: totals match the published documentation where it gives them; a small invented sample in each format is committed for the tests, never real rows.
- [ ] **12-P0-12 Rostering readers and an independent checker** (size M; needs 12-P0-10)
  - Build: readers for the two rostering sets, and a checker that recounts coverage, rest, hours and skills from the plain shift list without any product type. A runner that writes one table; results of both current solvers on every instance that fits their model.
  - Checks: the checker agrees with the competition's validator on published solutions; it finds each of 20 planted faults.
- [ ] **12-P0-13 Publish the baseline** (size S; needs 12-P0-9, 12-P0-12)
  - Build: `docs/engineering/workforce/scheduling-baseline.md`: B0 and B1 hours with their service, forecast error, solver time and gap by center size, the part of the forecast error that is pure chance (known for made-up centers, and the floor under A6), and which A-targets look wrong.
  - Checks: every number comes from a file made by the runner. If the terms of the rostering sets aren't cleared, it is published without them. **Stop point:** the maintainer reviews it before P2 starts.

**Exit:** A1, A2 and A3 pass, B0 and B1 are published, and the sealed set exists.

### P1. Forecasting

**Goal:** A6. **Entry:** 12-P0-1 and 12-P0-3. P1 and P2 can run side by side.

- [ ] **12-P1-1 Model seam and library** (size L; needs 12-P0-1, 12-P0-3)
  - Build: `IForecastModel` with `AddForecastModel<T>()`, `ForecastSeries` (values, calendar, gaps, marked days) and `ForecastResult` (mean and ranges) in `Forecasting.Core`; today's models moved behind it. `ForecastModelKind` stays readable in stored forecasts, and a new open model name is stored beside it.
  - Checks: for 200 random histories, the moved models give the same numbers as recorded before the move; a model from a test module appears in the picker.
- [ ] **12-P1-2 Rolling backtest and automatic choice** (size M; needs 12-P1-1)
  - Build: at least six origins, the forecast's real lead time, half-hour scores, bias, a tie rule toward the simple model, and results stored on the forecast in place of the one split.
  - Checks: on a series made by a known model the right family wins in at least 90% of 200 seeds; no value after an origin can reach the model (a test feeds poisoned later values).
- [ ] **12-P1-3 Seasonal naive and tuned smoothing** (size M; needs 12-P1-2)
  - Build: seasonal naive; damped additive and multiplicative smoothing with parameters found by a bounded search on the backtest; sudden level shifts handled.
  - Checks: agreement with published worked examples to their printed digits (source named in the test); a one-day outage moves the next week's forecast by less than 2%.
- [ ] **12-P1-4 Special days learned and planned** (size M; needs 12-P1-2)
  - Build: closures and holidays from the queue's Business Hours schedule through `IOpenHoursService`; past events and outages marked in the history; a "like this day" effect besides the multiplier; the learned effect suggested with the days it rests on. Movable holidays come from the schedule's date exceptions.
  - Checks: a holiday in the history no longer lowers the next same weekday; an event doubling volume last year is suggested as about 2; a closed day forecasts zero without an event. Journey: event editor and the days set aside.
- [ ] **12-P1-5 Regression with calendar and events** (size L; needs 12-P1-4)
  - Build: Poisson-type regression with a small penalty, fitted in C#: weekday, trend, yearly terms, days before and after holidays, month start and end, events and planner-named drivers such as a mailing.
  - Checks: known coefficients recovered within their standard error on generated data; stable with 5 weeks, all-zero days and one constant column.
- [ ] **12-P1-6 Curves within the day, and combining models** (size M; needs 12-P1-3)
  - Build: pooled weekday curves, curves weighted to recent weeks, and the median of the best three models as one more candidate.
  - Checks: with two weeks of history the half-hour error is no worse than today's on 95% of the open series; closed hours stay at zero.
- [ ] **12-P1-7 First-queue demand and distributions in the statistics** (size M; needs nothing)
  - Build: the added fields of 5.3 in Contact Center. The first queue comes from the first `CallQueued` event of the interaction (the interaction's own `QueueHistory` is never filled; either fill it on every path here or remove it). Histograms with fixed edges; a rebuild fills them for days whose interactions still exist.
  - Checks: over a week with overflow and transfers, first-queue demand adds up to offered contacts; the count at the planning group's own threshold matches a count from the interactions; a day whose interactions were removed keeps its old numbers; the query plan stays on the day index.
- [ ] **12-P1-8 Handle time forecast** (size M; needs 12-P1-2, 12-P1-7)
  - Build: level and pattern per queue with its own backtest, and a distribution for the simulator. Forecasts move to first-queue demand when the fields are there, and say so.
  - Checks: a planted 15% rise is followed within two weeks; the simulator fed with the histogram reproduces its mean and 90th percentile within 2%.
- [ ] **12-P1-9 Ranges** (size M; needs 12-P1-2)
  - Build: 10%, 50% and 90% values per half hour and day, by lead time, from the daily and within-day factors; a sampler for the simulator.
  - Checks: the 80% range holds 78% to 82% of values on generated data and 75% to 85% on the open real data; sampled days show the same day-to-day spread as the history.
- [ ] **12-P1-10 Forecasts that add up** (size M; needs 12-P1-6)
  - Build: reconciliation over pool, group and queue, and over day and half hour.
  - Checks: totals match to 1e-6; never a negative value; average error on the open data no worse than before, at every level.
- [ ] **12-P1-11 New queues and short histories** (size M; needs 12-P1-6)
  - Build: the rules of 5.4 for short histories, borrowing a shape from another group, and the "not measured" mark on the forecast, the staffing plan and proposals.
  - Checks: a queue with 0, 5, 13, 30 and 60 days of history gets the documented behavior; no page shows an accuracy that was never measured. Journey: forecast for a new queue.
- [ ] **12-P1-12 Forecast pages show accuracy and range** (size M; needs 12-P1-9)
  - Build: range on the charts, error by weekday, time and lead time, bias, forecast against actual for past forecasts, the `WorkforceForecastAccuracy` report data set, and the AI tools extended.
  - Checks: numbers on the page equal the library's for the same data; readable by keyboard and screen reader and in dark mode. Journey: make a forecast and read its accuracy.

**Exit:** one scored run on the sealed set. Its table goes into `scheduling-baseline.md`: A6 is met, or the shortfall and the next step are written down.

### P2. Staffing several skills together

**Goal:** the fewest agents of each skill mix per interval, proven by simulation. **Entry:** the maintainer has seen 12-P0-13.

- [ ] **12-P2-1 Make the router's policy callable** (size M; needs 12-P0-7)
  - Build: `RoutingPolicy` in `ContactCenter.Core`, pure functions over plain values: which queue a free agent serves next and which are skipped (from `AgentWorkSelector` and the loop in `QueuedVoiceWorkOfferService`), the points and ranks of the strategies, and who comes last after a decline or transfer (`RepeatOfferRouting`). The router's classes call them. No change in behavior.
  - Checks: the existing routing tests pass unchanged; a recorded log of 10,000 random decisions, reasons included, is the same before and after; the round-trip budget tests still pass; no weight or comparison of 2.5 is written in two places.
- [ ] **12-P2-2 Fast simulator** (size L; needs 12-P2-1)
  - Build: array-based `ContactCenterSimulator` that calls `RoutingPolicy`, with the same events as the reference, common random numbers per contact, days in parallel, and re-simulation of only the days that changed.
  - Checks: at least 100,000 contacts a second on one core of the A10 machine; no allocation per event after warm-up; the same seed gives the same result for any number of threads.
- [ ] **12-P2-3 Prove both simulators agree** (size M; needs 12-P2-2)
  - Build: a random state generator that covers every rule in 2.5, a comparison of single decisions and of whole days between both simulators, 200 short scenarios through the real `ActivityAssignmentService` and `QueuedVoiceWorkOfferService` on a test store, and shrinking of a failing case to its smallest form with the S2 kit.
  - Checks: A4; ten planted differences (for example a delay compared with "less than or equal") are all found; adding a routing strategy to Contact Center without its fast form fails a test. When another module registers a strategy of its own, the pool page says that its effect isn't simulated.
- [ ] **12-P2-4 Patience and answer delay from data** (size M; needs 12-P1-7)
  - Build: patience per queue, allowing for callers who were answered before they gave up; ring and answer delay from reservations; suggested values on the planning group, never applied silently.
  - Checks: a known patience is recovered within 5% from 5,000 generated calls at three service levels; a group with too few abandons says that it can't tell.
- [ ] **12-P2-5 Staffing pools and profiles** (size L; needs 12-P2-1)
  - Build: the `StaffingPool` record with list, editor, permissions, recipe and deployment steps; profiles from agents' memberships and skills on each date; warnings for a queue nobody in the pool can serve and for an agent in two pools. A scheduled agent is taken to sign in to every queue they are entitled to; 12-P2-10 shows where real sign-ins differ.
  - Checks: 500 agents in 20 queues give the right profiles for a hand-made case; a skill ending mid-period changes the profile that day. Journey: make a pool and read its profiles.
- [ ] **12-P2-6 Search for the fewest agents** (size L; needs 12-P2-3, 12-P2-5)
  - Build: `StaffingSearch`, steps 3 to 7 of 5.5, per half hour and without shifts: the learned constraints are solved by its own search in C#, since the shift model arrives in P3 and this library has no OR-Tools. 12-P3-9 joins them to shifts.
  - Checks: for one skill at constant demand, never more than one agent above the exact Erlang answer, over 200 cases; the simulated days per round, paired runs included, are recorded; for up to 3 profiles and 12 agents, equal to trying every combination in at least 95% of cases and never more than one agent above; every returned plan passes the confirmation run.
- [ ] **12-P2-7 Proven bound and headroom** (size M; needs 12-P2-6)
  - Build: the bound of 5.5 step 2 with contracts and presence, and a headroom card that names what limits it: work, presence or contracts.
  - Checks: no simulated plan that meets its goals ever lies below the bound, over 10,000 random plans; the reference centers where presence or contracts make 5% impossible are recognized. Journey: headroom of a small team.
- [ ] **12-P2-8 Staff for an uncertain forecast** (size M; needs 12-P1-9, 12-P2-6)
  - Build: a risk level on the pool ("meet the goal in 8 of 10 weeks like this"), simulated over sampled demand, and the hours each level costs.
  - Checks: over 500 held-out generated weeks, the share of weeks that meet the goal is within 5 points of the chosen level.
- [ ] **12-P2-9 Chats and messages** (size L; needs 12-P2-3)
  - Build: the messaging router's choice as a pure function in `Omnichannel.Messaging.Core`, plugged into the simulator by a startup in the `Workforce.ContactCenter` module that runs only when messaging is on, so neither side depends on the other; conversation length that grows with the number at once, learned from data; agents who also take calls.
  - Checks: the same kind of agreement test as A4 for messaging; with one conversation at a time and equal lengths it matches Erlang; a doubled load per agent lengthens conversations as set.
- [ ] **12-P2-10 Compare the simulator with real days** (size M; needs 12-P2-4, 12-P2-8)
  - Build: "Check against real days": replay real arrivals and real presence for past days and show predicted and actual service, waiting and occupancy per group, with likely causes of a difference. Uses the tenant's own data on the tenant's own site.
  - Checks: on a generated site whose statistics came from the simulator, the difference is within noise; A5 at the first tenant that agrees. Journey: check a week.
- [ ] **12-P2-11 Planning export for a tenant that agrees** (size M; needs 12-P2-5)
  - Build: so that a site that agreed in writing can give its weeks to the sealed set, an admin download for people who may manage forecasts and the whole workforce: interval statistics, queues' routing settings, skill profiles, templates, contracts, coverage and published shifts, with random ids, dates kept, small profiles merged below five people, and a page that lists every column before the download.
  - Checks: a test compares the columns with an approved list; no name, phone number, e-mail address or free text in an export of a site filled with marked values; the Audit Trail records the download. Journey: preview and download.
- [ ] **12-P2-12 Staffing plans on screen and in planning** (size M; needs 12-P2-7, 12-P2-8)
  - Build: the `StaffingPlan` page (agents per profile, predicted service, comparison with staffing each group alone), its use by the scheduler, `WorkforceStaffingPlan` report data, and the updated section 23 and progress of the workforce plan.
  - Checks: a pool with no shared skills gives the same totals as separate groups, within one agent; turning the pool off restores today's coverage exactly (A14). Journey: staff a pool.

**Exit:** A3 and A4 hold nightly, and the reference centers show the agents saved against separate staffing at the same service.

### P3. Shift optimization

**Goal:** A7, A8 and A10. **Entry:** 12-P0-4 and 12-P0-12. The full loop waits for 12-P2-6.

- [ ] **12-P3-1 Richer problem and proposal contracts** (size M; needs 12-P0-4)
  - Build: the optional parts of 5.3 on `ShiftScheduleProblem`, and on `ShiftScheduleProposal` start and segment times per shift, objective parts, bound, gap and reasons. `ScheduleSolverRun` stores them.
  - Checks: both existing solvers give the same answers for problems without the new parts; a solver from another module still compiles and works.
- [ ] **12-P3-2 Flexible starts and break windows** (size M; needs 12-P3-1)
  - Build: the new template fields with editor, validation, recipe, deployment and API; earliest and latest placement as parameters of the breaks rule.
  - Checks: a stored template without the fields behaves as before; a window outside the shift is refused; the rule reports a meal after the fifth hour when set so. Journey: template editor.
- [ ] **12-P3-3 Step A: shapes** (size L; needs 12-P3-1, 12-P3-2)
  - Build: the CP-SAT model of 5.6 step A in the OR-Tools module, with weighted coverage constraints, contracts, price per kind of minute and bound.
  - Checks: equal to complete enumeration on 200 small cases; the bound is never above the best known answer; model building grows in line with its size up to 500 agents.
- [ ] **12-P3-4 Step B: people** (size L; needs 12-P3-3, 12-P3-7)
  - Build: assignment with availability, time off, rest, rules, dated skills, preferences and price of change, in rounds over groups of workers and weeks; shapes that can't be filled go back to step A with a reason.
  - Checks: A8's checker finds nothing over 2,000 random problems; for teams up to 30 the steps cost at most 2% more hours than the single model on average, and the number is recorded.
- [ ] **12-P3-5 Step C: breaks** (size M; needs 12-P3-2)
  - Build: placement of all breaks of a day together against the coverage constraints, usable alone on an existing schedule ("Place breaks").
  - Checks: the known case where every break falls at 10:30 is solved; the rule's windows always hold; hours don't change; predicted service never drops against fixed breaks. Journey: place breaks on a draft.
- [ ] **12-P3-6 Scale, warm start and time budget** (size M; needs 12-P3-4, 12-P3-5)
  - Build: the time budget split between steps, a short limit for the built-in start, warm start from the current and last plans, memory and thread limits, and the quadratic rest rule replaced.
  - Checks: A10 measured and published; a run stopped at any of 50 random moments returns a valid plan or none; the result never uses more hours than its warm start at the same service.
- [ ] **12-P3-7 Labor rules as constraints** (size M; needs 12-P3-1)
  - Build: an optional compiler interface beside `ILaborRule` for the rules that limit shifts, reading the same rule instances; Block becomes a hard limit, an override rule a high price, Warn a small one; anything else is checked and repaired afterwards.
  - Checks: for each rule, 5,000 random weeks are judged the same by the compiled form and the evaluator; a test module's own rule is respected through the repair path.
- [ ] **12-P3-8 Price overtime, report cost** (size M; needs 12-P3-1)
  - Build: the price of a minute by kind in the solver, with overtime from the limits of the time clock policy and predictability pay hours, the same for everybody; planned overtime off by default. Afterwards, the schedule's cost from Staff pay rates, with a permission check, and "hours only" for planners who may not see pay.
  - Checks: the cost of 20 schedules matches the timesheet calculator's hours at the same rates; changing every pay rate changes the cost and not the schedule; a planner without the pay permission receives no amounts on the page, in the AI tool or in the API.
- [ ] **12-P3-9 Join staffing and shifts** (size L; needs 12-P2-6, 12-P3-6)
  - Build: the loop of 5.5 and 5.6 for a pool over a whole period, with the confirmation run and the removal of spare hours at the end.
  - Checks: on the open reference centers every accepted plan meets the service of 1.2 on fresh seeds; hours against B1 published per center, losses included.
- [ ] **12-P3-10 Preferences workers can state** (size M; needs 12-P3-1)
  - Build: the preference fields of 5.3, a My Work page, a manager view, personal data export and erasure, and weights on the pool.
  - Checks: a stated day off is met when that costs nothing and refused with a reason otherwise; preferences never weaken a rule or a service goal. Journey: My Work on a phone.
- [ ] **12-P3-11 Fairness over time** (size M; needs 12-P3-4)
  - Build: the counts of 5.9 over 13 weeks as an input and a page; the approved list of solver inputs with its test.
  - Checks: A13; ten equal workers over 13 generated weeks end within one weekend shift of each other when that costs no hours; new starters aren't given arrears. Journey: fairness page.
- [ ] **12-P3-12 Split shifts and part-time patterns** (size M; needs 12-P3-4)
  - Build: two stretches in one day where a site and worker allow it, with a longest gap; shortest stretch; fixed days off. Every place that assumes one shift a day is found and handled, among them the validators, the solvers, the board and adherence.
  - Checks: rest and daily hours count the whole day; off by default gives no split shift anywhere; the adherence of a split day matches a hand calculation.
- [ ] **12-P3-13 Say why it can't be done** (size M; needs 12-P3-4)
  - Build: the explanation of 5.6 in plain sentences, with up to three changes that would solve it and their hours.
  - Checks: for 100 problems with one planted conflict, the planted cause is named in at least 95, and nobody without a part in it is named; within 30 seconds for 100 workers.
- [ ] **12-P3-14 Keep the built-in solver useful** (size M; needs 12-P3-5)
  - Build: weighted coverage, break windows and start flexibility in `DefaultShiftScheduleSolver`; a clear notice of what OR-Tools would add.
  - Checks: valid proposals on every open instance; never worse than its present result; hours against the OR-Tools result published.

**Exit:** A7 and A8 on the sealed set (one run), A9 on the open half of the rostering instances and then once on the sealed half by its keeper, and A10. All tables go into `scheduling-baseline.md`.

### P4. The planner's work

**Goal:** a planner trusts, changes and accepts a proposal without a manual. **Entry:** 12-P3-1. 12-P4-2 waits for #1706.

- [ ] **12-P4-1 Scenarios side by side** (size M; needs nothing)
  - Build: make, copy, name and delete scenarios, choose the primary one, and compare two: hours, cost when allowed, coverage, rules and people changed.
  - Checks: publishing only ever uses the primary; deleting it is refused. Journey: compare two scenarios.
- [ ] **12-P4-2 Runs in the background** (size M; needs 12-P3-1)
  - Build: an Orchard Core job per run with progress, best result so far, cancel, the limits of 5.8, and a notice when it is done. **Auto-schedule** uses it too.
  - Checks: closing the browser changes nothing; a server restart ends the run as failed with the draft untouched; a second run for the same pool is refused politely; one tenant can't hold another's slot.
- [ ] **12-P4-3 The proposal page** (size L; needs 12-P3-9, 12-P4-1, 12-P4-2)
  - Build: current and proposed plan by day, half hour and person; hours, service with its interval, overtime, broken rules, fairness, gap, bound and headroom; and why a shift is there.
  - Checks: every number equals the stored proposal; 500 people over 4 weeks open in under 2 seconds with paged rows; no color-only meaning. Journey: read a proposal at desktop and phone width.
- [ ] **12-P4-4 Accept all, some or none, and keep the record** (size L; needs 12-P4-3)
  - Build: choose days, people or single shifts; the effect on service and rules is worked out again before the choice is saved; the draft changes and nothing else does; `ScheduleOptimizationDecision` is written. Report data for runs and decisions, retention with a default of 13 months, Audit Trail entries, and erasure for a person who left.
  - Checks: A12; a draft changed by someone else since the run asks for a new comparison instead of overwriting; undo restores the draft exactly; a decision can be traced to its inputs, version, seed and person; erasing a worker leaves the totals. Journey: accept two days and refuse one person.
- [ ] **12-P4-5 What if** (size M; needs 12-P4-3)
  - Build: named changes on a copy (10% more contacts, two agents trained in Spanish, a later opening, another goal) with the hours each costs or saves.
  - Checks: a "what if" never touches the live forecast, skills or draft; training one agent never raises the hours needed on 100 generated pools, because the earlier plan is still allowed and is where the search starts. Journey: train two agents.
- [ ] **12-P4-6 Assistant tools** (size M; needs 12-P4-4)
  - Build: AI tools to start a run, read a proposal and explain a shift, with the same permissions and team scope as the pages. There is no tool that accepts a proposal, and the existing publish tool stays as it is.
  - Checks: the tool access tests cover each one; pay is left out without its permission.

**Exit:** a planner who has not seen the feature finishes the journey of 12-P4-4 from the user manual alone.

### P5. During the day

**Goal:** the same quality within the day. **Entry:** 12-P1-9 and 12-P2-2.

- [ ] **12-P5-1 Update the forecast through the day** (size M; needs 12-P1-9)
  - Build: the rest of the day from the forecast, the day's contacts so far and how such differences carried on in the past, with a range; it replaces the fixed "half the difference" and always starts from the original forecast.
  - Checks: at 10:00, 12:00 and 15:00 on the open data, lower error for the rest of the day than today's rule on average; a single wild quarter hour moves it little; running it twice in a row changes nothing the second time.
- [ ] **12-P5-2 Service so far and expected** (size M; needs 12-P1-7, 12-P2-2)
  - Build: actual service at the planning group's own threshold, and predicted service for the rest of the day from who is really signed in.
  - Checks: G8 closed: goal and actual use one threshold; the prediction updates in under 5 seconds for 500 agents.
- [ ] **12-P5-3 Suggest break moves and voluntary offers** (size L; needs 12-P3-5, 12-P5-2)
  - Build: suggestions of three kinds only: move a break inside its window, offer time off, offer overtime; each with its effect on service and hours. A planner sends them. Offers use the existing `IntradayOffer`, with skills as an added condition and a fair order besides first come, first served.
  - Checks: the same rules as a published shift apply; a suggestion never leaves expected service below the goal when it was above; one day for 500 agents within 60 seconds. Journey: send two suggestions, then take one in My Work.
- [ ] **12-P5-4 Learn the real shrinkage** (size M; needs 12-P0-5)
  - Build: absence, late starts and unplanned breaks by weekday and time from saved adherence days and time off, suggested per group and never per person.
  - Checks: known shares are recovered from generated days within half a point; groups under ten agents show nothing below team level.

**Exit:** on replayed days with a planted surge and a planted lull, following the suggestions beats doing nothing in service and in hours.

### P6. Prove it in real use

**Goal:** A15. **Entry:** P3 exit and P4 exit, and a tenant that agreed in writing.

- [ ] **12-P6-1 Shadow mode** (size M; needs 12-P4-3)
  - Build: a weekly run beside the planners' own schedule that changes nothing and records both, then judges both on what really happened. The page is shown only to people the site names.
  - Checks: no notice, draft or calendar change in a month of simulated runs; results stay out of ordinary reports.
- [ ] **12-P6-2 Trial analysis, plan and notices** (size M; needs 12-P6-1)
  - Build: the calculation of 1.2 for real weeks: weeks as the unit, correction for volume, an interval that allows for neighboring weeks resembling each other, and the number of weeks needed to see a 5% difference given the site's own week-to-week variation. `docs/engineering/workforce/scheduling-trial.md`: at least 4 shadow weeks; then weeks assigned to old or new by lot before they start; stop rules (service 5 points below goal two days running, any Block violation, or a complaint about fairness that can't be explained); draft notices for agents and their representatives, for legal review.
  - Checks: on 1,000 generated trials with no real effect, a "significant" saving appears in at most 6.5% (5% plus chance); with a planted 5% effect, the stated number of weeks finds it in at least 77% (80% less chance). A person signs the document off (section 9).
- [ ] **12-P6-3 Run the trial and write it up** (size S; needs 12-P6-2)
  - Build: the anonymous result, good or bad, and the fixes it leads to as new items.
  - Checks: A15; the site agrees to what is published.
- [ ] **12-P6-4 Close** (size S; needs 12-P1-12, 12-P3-13, 12-P3-14, 12-P4-6, 12-P5-3, 12-P5-4)
  - Build: user manual pages, setup guide, changelog, the building-blocks catalog rows for the new libraries, the final sealed run, and the wording of 1.2.
  - Checks: every line of section 4 has a link to its evidence or the words "not met". It doesn't wait for 12-P6-3: without a trial, A15 stays open and the docs say so.

**Exit:** section 4 is answered line by line.

## 7. Tests

**What builders write**

- Tests first for every engine, with values worked out by hand or from a named publication, and randomized tests that print their seed.
- Time: spring and autumn clock changes, a team in another zone than the site, overnight shifts, and weeks that cross a year end.
- Recorded results for A14 before each refactoring.
- Every item with a screen ships its Playwright journey (named above) at desktop and phone width, its UX checklist and its docs, as `AGENTS.md` requires. There is no Workforce journey in [the Playwright project](../../../tests/CrestApps.OrchardCore.PlaywrightTests) yet, so the first item with a screen adds the folder.
- Architecture tests: Contact Center never references Workforce; the approved list of solver inputs; no new caller of the publish methods; every routing strategy has a fast form.
- The benchmark project isn't part of the pull request build. A small smoke run (one center, one week) is, so that it can't rot.

**What builders don't see** (S4, filled and held by others)

- Other centers and seeds, the later weeks of the public data, half the rostering instances, and a tenant's later weeks if one agrees.
- Planted faults, scored by whether the open tests find them: a routing rule off by one, a break counted twice, one leaked future value in the backtest, a rule compiled a little too loosely, and a saving measured at lower service.
- Only totals come back: the score per criterion and pass or fail, never the center or week.

**Rules against fooling ourselves**

- Made-up centers find defects. They are never the only evidence for a claim in the user docs.
- One sealed run per merged phase, and every run is logged with its commit. A result that needed several tries says so.
- Losses are published with gains: every center appears in the table.

## 8. Risks and the hardest part

**The hardest part is evidence, not mathematics.** There is little open data with skills, agents and intervals together, and the best set may not be allowed for this project. A saving in a simulator we wrote ourselves convinces nobody unless the simulator is first shown to agree with formulas (A3), with the real router (A4) and with real days (A5). Those three come before any claim about hours.

| Risk | What limits it |
|---|---|
| The P0 fixes move hours by themselves | They can go either way: G1's fix adds hours, G2's removes some. B0 and B1 are both reported with their service, and only B1 counts. If B1 leaves little headroom, the maintainer sees that at 12-P0-13 and can stop there with a better product. |
| The simulator is right on average and wrong in the tail | Confirmation with fresh seeds, the half-hour limit in 1.2, and comparison with real days before a tenant acts on it. |
| Cuts learned from simulation exclude the best plan | Start near the goal, where service rises evenly; compare with complete enumeration on small cases; call only proven bounds proven. |
| The router changes and the simulator doesn't | Shared pure functions, and a test that fails when a strategy has no fast form. |
| Tight schedules break when people are ill | Risk level (12-P2-8), learned shrinkage (12-P5-4), and robustness tests with 5% more absence than planned. |
| Agents experience worse shifts | Preferences, fairness counts, a price on change, fixed shifts inside the notice period, and stop rules in the trial. |
| Long runs hurt the website | Limits of 5.8 and the A10 check. A separate worker process is an option if that fails. |
| The solver gives different answers each run | Reproducible mode for tests and audit; the seed, limits and version are stored. A normal run may still vary with machine load, and the page says so. |
| It only pays for large centers | Headroom shown first; the corrected forecast and break placement help small ones anyway. |
| Planners see more hours after the G1 fix and distrust the tool | The changelog and the board say what changed; the coverage score is then measured against the whole need. |
| The plan grows past its worth | Stop points after P0, P2 and P3, each useful alone. |

## 9. What needs a person

| What | Who | Blocks | What goes on without it |
|---|---|---|---|
| Reading and accepting the terms of each public data set; asking the Technion laboratory whether this project may use its data; asking the rostering authors about reuse | Maintainer | 12-P0-11 and 12-P0-12 for that set | Made-up centers, and any set already cleared |
| Permission in writing to use a tenant's planning data, and for how long | Maintainer with the tenant; the tenant's privacy contact | A5, use of 12-P2-11, 12-P6-1 onward | Everything through P5 on generated sites |
| Someone who builds nothing here to fill and keep the sealed set | Maintainer, with project 02 | A6, A7 and A9 as claims | Open results, marked as open |
| An experienced contact center planner to check assumptions (goals, shrinkage, break rules, what makes a shift bad) and to try the proposal page | Maintainer finds one | P4 exit | Building; the page is marked as not yet reviewed |
| A labor lawyer: notice laws, the age rules, whether contact centers are covered, and whether the EU AI Act's work category applies | Maintainer | Statements about law in the docs, and a trial in that place | The rules as settings, with no legal claim |
| Information to, and where required agreement of, workers' representatives before a trial | The tenant | 12-P6-3 | Shadow mode only if the same people agree to it |
| A machine of the A10 size for published timings | Maintainer | A10 as a published number | Relative timings on any machine |
| Review of 12-P0-13 | Maintainer | Start of P2 | P1 |

## 10. Dependencies and shared work

- **S2 Seeded simulation kit** (owner 09). Tests here use its virtual clock, seeds and shrinking to drive the real services and to shrink failures (12-P2-3). The simulator in the product can't depend on a test library, so its event queue lives in `Workforce.ContactCenter.Core`. If S2 isn't there yet, 12-P2-3 builds the shrinking part to S2's design.
- **S4 Sealed checks** (owner 02). 12-P0-9 delivers the runner's entry point; 02 delivers the private place and the rules.
- **S1 Databases and upgrade rehearsal** (owner 02). The new indexes and added statistics fields join its restored site.
- **S3 Reference company** (owner 04). It gets a small contact center from the generator of 12-P0-6 when it needs one. The large centers stay here.
- **Project 07** (calls and one calling-rules gate) changes outbound paths. The simulator reads routing for inbound work only, so the two meet only in `ContactCenter.Core`; 12-P2-1 should merge between its changes to routing files.
- **Pull request #1706.** 12-P4-2 and 12-P6-1 are written as jobs and wait for it. 12-P1-7 touches the statistics roller that it moves into a job: rebase after it.
- **Pull request #1319.** It adds a publish check for changes to published shifts and touches Workforce's permissions and scope service. 12-P0-4, 12-P4-1 and 12-P4-4 follow it.
- **Pull request #1558, Resource Planning.** It plans hours of demand by role over weeks and leaves shift rostering to Workforce. Its capacity can read published shifts, as designed. It could later forecast ticket volumes with `Forecasting.Core`; this plan doesn't change it.
- **Libraries.** `Google.OrTools` 9.15.6755 is already in [Directory.Packages.props](../../../Directory.Packages.props). No other package is needed.
- **Order inside the plan.** 12-P0-2 to 12-P0-5 first, one after another because they touch the same files; then the rest of P0. After that P1 and P2 side by side; 12-P3-1, 12-P3-2, 12-P3-7, 12-P3-8 and 12-P4-1 can start early.

## 11. Open questions

| # | Decision needed | Recommendation | Default if nobody answers |
|---|---|---|---|
| Q1 | Is B1 (the corrected system) the right comparison for the 5%? | Yes, with B0 and its service shown beside it, and the average over all centers beside the average over centers with 5% headroom. | B1 |
| Q2 | The service definition in 1.2: weekly goal, 5% of half hours, 20 points, 0.5 points of abandons and of voicemail and callbacks. | Accept for the benchmark; a tenant sets its own for a trial. | As written |
| Q3 | Should 12-P0-2 to 12-P0-5 ship at once, ahead of the rest? | Yes. G1 affects every site that schedules from a forecast whose need changes within the half hour, and the board shows less need than there is. | Yes, first |
| Q4 | Does a proposal need OR-Tools? | Recommended above about 30 people, never required. | Built-in solver with a notice |
| Q5 | May planned overtime and split shifts be proposed? | Off until a site turns them on. | Off |
| Q6 | Simulate agents who mix inbound work with paced outbound dialing? | Not now. Take campaign time off availability, and revisit when a tenant needs it. | Taken off availability |
| Q7 | Must a second person approve an accepted proposal? | Not by default. If a site asks, register it with the Approvals module instead of building a private step. | No |
| Q8 | How long are proposals kept? | 13 months, to cover a year's comparison, then only totals. | 13 months |
| Q9 | Show pay cost to planners? | Only with the permission that already shows pay. | Hours only |
| Q10 | What if 12-P0-13 shows that B1 leaves less than 5% headroom at most reference centers? (Its first estimate uses the workload bound of 5.5 step 2; 12-P2-7 makes it exact.) | Finish P1, 12-P3-2, 12-P3-5 and P4, and restate the goal. | Stop after P1 and ask |
| Q11 | Try gradient boosting for forecasts? | Not while its native package has no Linux Arm64 files. If that changes: a throwaway trial on the open data, kept as an add-on only if it lowers half-hour WAPE by at least 5% relative to the models of P1. | No |
| Q12 | How is B1 set up where agents hold several skills? A forecast writes coverage without a skill, so one team per group overstaffs and one shared team ignores skills. The choice can decide the whole result. | Run both (one team per group by each agent's first queue; one team with skill requirements entered) and compare with whichever meets the service with fewer hours. List apart, outside the number, a center where neither can be tuned to meet it. Settle before 12-P0-9. | Both, the better one counts |
| Q13 | May the user docs give a percentage that rests on made-up centers only? Section 7 says they are never the only evidence, and the one public multi-skill set may not be usable. | No: publish it in `scheduling-baseline.md`, and in the user docs only with real data behind it. | No |
| Q14 | Keep A9? The best published rostering values score objectives (INRC-II: seven weighted soft constraints, week by week) that the product's problem does not express, and the multi-activity instances need several activities inside a shift. | Drop A9 and the rostering sets, keeping the independent checker of 12-P0-12 for A8. | Keep, only for instances whose whole objective the problem can express; expect none |

## 12. Assumptions and what was not verified

- **What was run, and what was seen (2026-12-28).** Release build of `main` at 159a3d2b with one temporary test in `CrestApps.OrchardCore.Tests`, since removed. It used the real `ForecastService`, `ICoverageService`, `ISchedulePlanningService` and built-in solver on the test project's SQLite harness; only the statistics reader was a stand-in, with 8 identical weeks of Monday to Friday, 08:00 to 20:00, 300 seconds handle time, and the planning group's defaults (80% in 20 seconds, 85% occupancy, 30% shrinkage). The forecast was made with weighted history and activated, then read back three ways. Smooth days follow half a sine wave raised to 1.5, with a floor of 10% of the peak. The team had 24, 24, 60 and 130 people, who could start 8-hour shifts without breaks at 8:00, 10:00 and 12:00 (on the flat day everybody works all five days, which is why the target isn't reached). "Wanted" takes the higher quarter of each half hour.

| Day (peak contacts per quarter hour) | Peak agents needed / scheduled | Wanted, Monday | Demand at 15 min | At 30 min (board and auto-scheduler agree) | At 60 min | Shifts a week, at 30 / at 15 | Target covered at 30 / at 15 | Quarter hours under minimum, at 30 / at 15 (of 240) |
|---|---|---|---|---|---|---|---|---|
| Flat (20) | 10 / 15 | 180 h | 180 h | 180 h, 24 of 24 half hours | 180 h | 120 / 120 | 86.7% / 86.7% | 0 / 0 |
| Smooth (20) | 10 / 15 | 131 h | 128 h | 92 h, 16 of 24 | 42 h | 100 / 105 | 94.5% / 99.8% | 25 / 0 |
| Smooth (60) | 25 / 36 | 302 h | 294.5 h | 91 h, 6 of 24 | 0 h | 175 / 235 | 87.7% / 99.5% | 40 / 0 |
| Smooth (150) | 59 / 85 | 686.5 h | 668.25 h | 85 h, 2 of 24 | 0 h | 425 / 525 | 92.3% / 99.4% | 25 / 0 |

- What the run doesn't show: the schedule suffers less than the demand, because long shifts that cover a peak also cover hours that had lost theirs; other shapes, shift lengths and the OR-Tools solver may differ. Real histories change more from one quarter hour to the next than a smooth curve does. The page itself was not opened; its 30-minute constant was read in the code.
- A second run at review (2026-12-28) used the built `ForecastEngine`, `ForecastService.Staff` and `Rows` and the built-in solver, with the auto-scheduler's half-hour condition copied into the script. It gave the same effect with somewhat different figures on the smooth days (the exact curve isn't recorded above). With 8 weeks of Poisson counts around a flat 20 and 60, the auto-scheduler's demand kept 51.5 of 175.5 and 161 of 428 agent hours.
- G2 to G16 were read in the code, not run; G13's count is arithmetic.
- Whether every inbound path records a `CallQueued` event that names the first queue (12-P1-7; `ActivityQueueService` writes one on every enqueue and every overflow) and every spot that assumes one shift a day (12-P3-12) still have to be traced in full.
- The Technion, New York City and scheduling benchmark sites could not be opened from here. Their contents and terms come from search results and need a person to read them. Best published values for the rostering instances were not found.
- The terms in the data table are from search extracts, except the GPL-3 of `fpp3`, which was read in its `DESCRIPTION` file; the two descriptions of the US Bank set contradict each other. Published papers were read as abstracts and search extracts, not in full. No saving they report is repeated here, and none is assumed.
- The legal statements in 5.9 come from secondary sources and are to be confirmed against the texts: the EU AI Act's Annex III and its amendment, the UK guidance (which its author says is under review), and the notice laws.
- LightGBM's platforms and the MIT licenses of LightGBM and MathNet.Numerics were read in the NuGet packages. OR-Tools: the method names for hints, bounds and infeasibility were found in the 9.15 .NET assembly. The parameters for repeatable runs were found only in forum answers, which also say that this mode is slower.
- The A-numbers marked *target* and the figures in 5.7 are choices with reasons, not measurements.
- Pay rules beyond daily, weekly and seventh-day overtime, such as shift premiums, are only priced where the time clock already knows them.

**Sources used on 2026-12-28**

- Atlason, Epelman, Henderson (2004), "Call center staffing with simulation and cutting plane methods": <https://www.doi.org/10.1023/B:ANOR.0000019095.91642.BB>
- Cezik, L'Ecuyer (2008), "Staffing Multiskill Call Centers via Linear Programming and Simulation": <https://pubsonline.informs.org/doi/references/10.1287/mnsc.1070.0824>
- Avramidis, Chan, Gendreau, L'Ecuyer, Pisacane (2010), "Optimizing daily agent scheduling in a multiskill call center": <https://eprints.soton.ac.uk/149997/1/scheduling-multiskill_EJOR.pdf>
- Avramidis, Deslauriers, L'Ecuyer (2004), "Modeling Daily Arrivals to a Telephone Call Center": <https://pubsonline.informs.org/doi/references/10.1287/mnsc.1040.0236>
- Ibrahim, Ye, L'Ecuyer, Shen (2016), "Modeling and forecasting call center arrivals": <https://www.gerad.ca/papers/G-2015-78.pdf>
- Technion SEE Laboratory data: <https://seelab.net.technion.ac.il/data/>, and the 2025 paper that uses the US Bank set: <https://arxiv.org/abs/2506.20543>
- `bank_calls`: <https://pkg.robjhyndman.com/fpp3/reference/bank_calls.html>
- License of `fpp3`: <https://raw.githubusercontent.com/robjhyndman/fpp3package/master/DESCRIPTION>
- Native files of LightGBM 4.7.0: <https://www.nuget.org/packages/LightGBM/4.7.0>
- New York City 311 Call Center Inquiry: <https://catalog.data.gov/dataset/311-call-center-inquiry>
- INRC-II rules: <https://arxiv.org/abs/1501.04177>
- Qu, Curtois (2020), multi-activity shift scheduling: <https://www.scitepress.org/Papers/2020/91181/91181.pdf>
- UK guidance on automated decisions and monitoring workers: <https://ico.org.uk/for-organisations/uk-gdpr-guidance-and-resources/employment/monitoring-workers/what-do-we-need-to-do-if-we-use-monitoring-tools-that-use-solely-automated-processes/>
- EU AI Act timing (secondary): <https://fpf.org/blog/the-ai-act-implementation-timeline-what-changes-under-the-ai-omnibus>
- Notice laws overview (secondary): <https://shift.hks.harvard.edu/wp-content/uploads/2026/07/fww_factsheet_report_final.pdf>
