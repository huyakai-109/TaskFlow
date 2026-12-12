/**
 * Mirrors the API's response envelope and the task model.
 *
 * The envelope matches `TaskFlow.Api/Models/Responses/Base` (ASP.NET serialises
 * those types in camelCase). The task shape follows `docs/features/f01-workflow.md`.
 * Field names here are a contract with the API — change them only together with it.
 */

export type TaskStatus = 'Backlog' | 'Todo' | 'InProgress' | 'Review' | 'Done'

export type TaskPriority = 'Urgent' | 'High' | 'Normal'

/** `TaskSortOrder` (f10-read-models-and-sort.md §1) — `priority` is F03's own rule and the default; `Done` ignores every value server-side. */
export type BoardSort = 'priority' | 'dueDate' | 'newest'

/** The four columns that F03 orders by priority; `Done` has its own rule. */
export const ACTIVE_STATUSES: readonly TaskStatus[] = ['Backlog', 'Todo', 'InProgress', 'Review']

export const BOARD_COLUMNS: readonly TaskStatus[] = [...ACTIVE_STATUSES, 'Done']

export interface ValidateRes {
  key: string
  errors: string[]
}

/** `ExecutionRes` — the base every response extends. */
export interface ExecutionRes {
  success: boolean
  errorCode?: string | null
  error?: string | null
  validates?: ValidateRes[] | null
}

/** `ResultRes<T>` */
export interface ResultRes<T> extends ExecutionRes {
  result?: T | null
}

/** `PaginationRes` */
export interface PaginationRes {
  pageNumber: number
  pageSize: number
  totalPages: number
  totalItems: number
  currentCount: number
}

/** `PaginationResultRes<T>` */
export interface PaginationResultRes<T> extends ResultRes<T> {
  pagination?: PaginationRes | null
}

/** `AssigneeRes` */
export interface Assignee {
  id: number
  userName: string
}

/**
 * `UserRes` — `GET /users` (`docs/features/f02-capacity.md` T4), the assignee
 * picker's roster. `role` is the role's display name (`UserResDto.Role`), a
 * plain string on the wire, not an enum `JsonStringEnumConverter` controls —
 * unlike `TaskStatus`/`TaskPriority` above. `displayName`/`avatarUrl`/
 * `isActive` are additive (f08-accounts-profile.md "GET /users"); a
 * deactivated user is still listed (`isActive: false`) so historic names
 * keep rendering.
 */
export interface UserListItem {
  id: number
  userName: string
  role: string
  displayName: string | null
  avatarUrl: string | null
  isActive: boolean
}

/** `MeRes` — `GET /me` (f08-accounts-profile.md "Self API"). */
export interface Me {
  id: number
  userName: string
  displayName: string | null
  role: string
  avatarUrl: string | null
}

/** `MeSummaryRes` — `GET /me/summary` (f10-read-models-and-sort.md §6). */
export interface MeSummary {
  inProgress: number
  completedThisWeek: number
  weekStart: string
  weekEnd: string
}

/** `UserAdminRes` — admin-only user detail/list rows (f08-accounts-profile.md "Admin API"). */
export interface UserAdmin {
  id: number
  userName: string
  displayName: string | null
  role: string
  isActive: boolean
  deactivatedAt: string | null
  mustChangePassword: boolean
  isLockedOut: boolean
  /** End of the current lockout (UTC ISO); null unless `isLockedOut` (f12 G1). */
  lockoutEnd: string | null
  accessFailedCount: number
  /** f12 §4.5: projects where this user is the only active Manager (a count only; Admin never sees project names). */
  soleManagerOfProjectCount: number
  createdAt: string
  avatarUrl: string | null
}

export type AccountRole = 'Admin' | 'Manager' | 'Member'

/** `WorkflowRes` — `GET /workflow` (f10-read-models-and-sort.md §4). Replaces the client literal `IN_PROGRESS_LIMIT` display and browser-date "today" approximations. */
export interface Workflow {
  maxInProgressPerAssignee: number
  timeZone: string
  today: string
  overdueScan: {
    lastFiredAt: string | null
    nextFireAt: string | null
  }
}

/**
 * `AllowedTransitionRes` — one legal next move for *this* caller, with the
 * transition table, permissions, holder-only (D11) and the "someone else
 * moves it out of Review" rule (D5) already applied server-side. `operation`
 * distinguishes an ordinary move from the reopen operation, which
 * `requiresReason`. Never re-derive the transition table on the client —
 * only read this list.
 */
export interface AllowedTransition {
  status: TaskStatus
  operation: 'Move' | 'Reopen'
  requiresReason: boolean
  /**
   * `Todo→InProgress` on an unassigned task, offered to a caller who holds
   * `AssignTasks` (Revision R2 "Wire changes") — the client runs "take it
   * and start" (assign self, then move with the returned version) instead
   * of a bare move, which would fail `Task.Move.AssigneeRequired` anyway.
   */
  requiresTakeover: boolean
}

/** `TaskSearchItemRes` — `GET projects/{id}/tasks/search` (f12 §3, Task search (topbar)): a slim row, no project name, no paging. */
export interface TaskSearchItem {
  id: number
  title: string
  status: TaskStatus
  priority: TaskPriority
  assignee: Assignee | null
  dueDate: string | null
  isOverdue: boolean
}

/** `TaskSummaryRes` — board card, per `docs/features/f01-workflow.md` T5. */
export interface TaskSummary {
  id: number
  /** f12 §3, additive: the task's project. */
  projectId: number
  /** f12 §3: filled by `GET tasks` only; null on the board. */
  projectName?: string | null
  title: string
  status: TaskStatus
  priority: TaskPriority
  assignee: Assignee | null
  /** Calendar date, `yyyy-MM-dd`, or null. Never a timestamp — see F05. */
  dueDate: string | null
  isOverdue: boolean
  /** UTC instant, set when the task was approved into `Done`. */
  completedAt: string | null
  /** Concurrency token; sent back on every write (not used until slice 1.6). */
  version: string
  allowedTransitions: AllowedTransition[]
  /**
   * Revision R2 wire changes: caller holds `AssignTasks`, status is not
   * `Review`/`Done`, and the caller is not already the assignee — "Take
   * over" renders strictly from this flag, never inferred from role/status
   * client-side (the client's own status check is a defensive mirror of the
   * same rule, not the source of truth).
   */
  canTakeOver: boolean
  /** Caller holds `AssignAnyone` and status is not `Review`/`Done`. */
  canAssignOthers: boolean
  /**
   * f11 ADR 0009 (+3 fields, additive); A1 (ADR 0010) adds `reviewCompletedAt`
   * and `canFinishReview`, and renames `canReleaseReview` to
   * `canStepOffReview`. `reviewer` is `AssigneeRes`-shaped, same as
   * `assignee` — display name resolved from `GET /users` the same way.
   * `canTakeReview`/`canFinishReview`/`canStepOffReview` are server flags,
   * never re-derived client-side (f11 "Shapes"). "Mark Done" has no
   * dedicated flag — it is offered iff `allowedTransitions` contains `Done`.
   */
  reviewer: Assignee | null
  /** A1 — set only once the reviewer has finished (`FinishReview`); implies `reviewer` is set. */
  reviewCompletedAt: string | null
  canTakeReview: boolean
  /** A1 — Review, caller = reviewer, not yet finished, `ReviewTasks`. */
  canFinishReview: boolean
  /** A1, renamed from `canReleaseReview`. */
  canStepOffReview: boolean
}

/** `BoardColumnRes` — always present for all five statuses, even when empty. */
export interface BoardColumn {
  status: TaskStatus
  items: TaskSummary[]
  pagination: PaginationRes | null
}

/** `BoardRes` */
export interface Board {
  columns: BoardColumn[]
}

/** `TaskDetailRes` — `TaskSummaryRes` plus the detail-only fields (T5 endpoint 2). */
export interface TaskDetail extends TaskSummary {
  description: string | null
  createdAt: string
  createdBy: number
  updatedAt: string
}

/**
 * `TaskHistoryEvent` enum, wire names (`f01-workflow.md` T1). f11 adds
 * `ReviewTaken`/`ReviewSteppedOff` (Gate 1); A1 renames `ReviewReleased` to
 * `ReviewSteppedOff` (int 10 unchanged, unreleased so no client break) and
 * adds `ReviewCompleted` (14).
 */
export type TaskHistoryEvent =
  | 'Created'
  | 'StatusChanged'
  | 'AssigneeChanged'
  | 'PriorityChanged'
  | 'DueDateChanged'
  | 'Reopened'
  | 'OverdueMarked'
  | 'Deleted'
  | 'ReviewTaken'
  | 'ReviewSteppedOff'
  | 'ReviewCompleted'
  | 'TimeLogged'
  | 'TimeEntryEdited'
  | 'TimeEntryDeleted'

/**
 * `TaskHistoryRes` — one append-only entry (F04). `message` is already a
 * human-readable sentence built server-side (`TaskHistoryMessages.Build`);
 * the client renders it as-is rather than re-deriving copy from the
 * structured fields.
 */
export interface TaskHistoryEntry {
  id: number
  taskId: number
  event: TaskHistoryEvent
  actorUserId: number | null
  actorName: string | null
  fromValue: string | null
  toValue: string | null
  reason: string | null
  occurredAt: string
  occurredAtLocal: string
  message: string
}

/**
 * `TaskNotificationEvent` enum — `ReturnedForRework` was the only MVP value
 * (F01 D7); f11 R14 adds `Assigned`/`Reopened`/`ReviewTaken` (Gate 1), A1
 * adds `ReviewCompleted`. A value this union does not yet know about is
 * still valid wire data (a future event added server-side before the client
 * catches up) — callers must fall back to generic copy for anything outside
 * this list, never assume exhaustiveness.
 */
export type TaskNotificationEvent = 'ReturnedForRework' | 'Assigned' | 'Reopened' | 'ReviewTaken' | 'ReviewCompleted'

/** `NotificationRes` — R2-2 (f06-notification-history.md) adds `task`/`actor`, additive; f11 adds `reason` (additive). */
export interface TaskNotification {
  id: number
  taskId: number
  /** f12 §3, additive: the notification's project, shown as a neutral chip. */
  projectId: number
  projectName: string
  event: TaskNotificationEvent
  isRead: boolean
  readAt: string | null
  createdAt: string
  task: { id: number; title: string }
  /** The user who sent the task back/assigned/reopened/took the review; `null` for a legacy row (no backfill, F06 AC8). */
  actor: { id: number; userName: string } | null
  /** f11 R14 — set only for `Reopened`, `null` otherwise, including every legacy row (AC22). */
  reason: string | null
}

/**
 * F09 Reports (`docs/features/f09-reports.md` "Technical contract", replaces
 * Activity). Field names and nullability mirror the contract exactly —
 * change them only together with it.
 */
export type ReportGranularity = 'Day' | 'Week' | 'Month' | 'Quarter'

export type ReportTaskMetric = 'Done' | 'OnTime' | 'Late' | 'NoDueDate' | 'SentBack' | 'Reopened' | 'OverdueMarked' | 'TakeOver'

export type ReportExportDataset = 'Buckets' | 'Members' | 'Tasks'

/** `Distribution` — median/p85 in whole seconds, `null` for p85 whenever `sampleSize < smallSampleThreshold` (R16). Never a mean. */
export interface ReportDistribution {
  sampleSize: number
  medianSeconds: number | null
  p85Seconds: number | null
  lowSample: boolean
}

/** `Rate` — `value` 0..1 (4 dp), `null` when `denominator` is 0. */
export interface ReportRate {
  value: number | null
  denominator: number
  lowSample: boolean
}

/** `MetricSet` — one bucket's or one member's figures, every branch of the scorecard. */
export interface ReportMetricSet {
  delivery: {
    done: number
    byPriority: { urgent: number; high: number; normal: number }
  }
  speed: {
    cycleTime: ReportDistribution
    leadTime: ReportDistribution
    reviewWait: ReportDistribution
  }
  reliability: {
    onTime: number
    late: number
    noDueDate: number
    onTimeRate: ReportRate
    overdueMarked: number
  }
  quality: {
    submissionsDecided: number
    sentBack: number
    reworkRate: ReportRate
    reopenedAfterDone: number
  }
  /** `null` when the bucket's `hasData` is false. Replaces `avgInProgress`/`capacityUtilization` (2026-11-22, R8 — user decision: ticket counts, not time-weighted averages). */
  load: { ticketsWorked: number } | null
  attribution: { takeOvers: number; takenFrom: number }
}

/** `TeamMedian` — the per-member comparison line, `null` for team scope and for a caller without `ViewReports` (f09 Q3). No `avgInProgress`/`capacityUtilization` (2026-11-22, R8 — moot, there is nothing to average or divide by the limit any more). */
export interface ReportTeamMedian {
  contributors: number
  done: number | null
  cycleTimeMedianSeconds: number | null
  leadTimeMedianSeconds: number | null
  reviewWaitMedianSeconds: number | null
  onTimeRate: number | null
  overdueMarked: number | null
  reworkRate: number | null
}

export interface ReportSubject {
  id: number
  userName: string
  displayName: string | null
  avatarUrl: string | null
  isActive: boolean
}

export interface ReportMeta {
  scope: 'Member' | 'Team'
  userId: number | null
  from: string
  to: string
  granularity: ReportGranularity
  timeZone: string
  weekStartsOn: 'Monday'
  dataAvailableSince: string | null
  generatedAt: string
  smallSampleThreshold: number
  inProgressLimit: number
}

export interface ReportBucket {
  start: string
  end: string
  isPartial: boolean
  hasData: boolean
  metrics: ReportMetricSet
}

/** `ReportScorecardRes` — `GET /reports/scorecard`. */
export interface ReportScorecard {
  meta: ReportMeta
  subject: ReportSubject | null
  totals: ReportMetricSet
  teamMedian: ReportTeamMedian | null
  buckets: ReportBucket[]
}

/** `ReportTeamRes` — `GET /reports/team`, always weekly (R14). */
export interface ReportTeam {
  meta: ReportMeta
  team: { totals: ReportMetricSet; contributors: number; unassignedOverdueMarked: number }
  teamMedian: ReportTeamMedian
  members: { user: ReportSubject; totals: ReportMetricSet }[]
  heatmap: {
    weeks: { start: string; end: string; isPartial: boolean }[]
    /** Integer ticket counts per week, `null` = no data (2026-11-22, R8 — replaces `avgInProgress`). */
    rows: { userId: number; ticketsWorked: (number | null)[] }[]
  }
}

/** `ReportTaskRes` — one row in the `GET /reports/tasks` drill-down list. */
export interface ReportTask {
  taskId: number
  title: string
  isDeleted: boolean
  metric: ReportTaskMetric
  creditedUser: { id: number; userName: string; displayName: string | null } | null
  occurredAt: string
  occurredAtLocal: string
  priority: TaskPriority
  dueDate: string | null
  cycleTimeSeconds: number | null
  leadTimeSeconds: number | null
}

/** `TimeEntryKind` wire names (f11 R8). */
export type TimeEntryKind = 'Work' | 'Review'

/** `TimeEntryRes.user` / `TimeSummaryRes.byUser[].user` (f11 "Shapes"). Deactivated and deleted users stay listed with `isActive: false` (R13). */
export interface TimeEntryUser {
  id: number
  userName: string
  displayName: string | null
  isActive: boolean
}

/** `TimeEntryRes` — `canEdit`/`canDelete` are server flags (owner and inside the 7-day window), never re-derived. */
export interface TimeEntry {
  id: number
  taskId: number
  kind: TimeEntryKind
  minutes: number
  /** `yyyy-MM-dd`, a local date in the workflow zone. */
  workedOn: string
  note: string | null
  user: TimeEntryUser
  createdAt: string
  updatedAt: string
  version: string
  canEdit: boolean
  canDelete: boolean
}

export interface TimeLimits {
  minMinutesPerEntry: number
  maxMinutesPerEntry: number
  maxMinutesPerDay: number
  maxBackdateDays: number
  editWindowDays: number
  noteMaxLength: number
}

export interface TimeSummaryByUser {
  user: TimeEntryUser
  workMinutes: number
  reviewMinutes: number
}

/** `TimeSummaryRes` — `today` is the server's local date; `canLogWork`/`canLogReview` decide which kinds the dialog enables. */
export interface TimeSummary {
  taskId: number
  workMinutes: number
  reviewMinutes: number
  totalMinutes: number
  byUser: TimeSummaryByUser[]
  canLogWork: boolean
  canLogReview: boolean
  today: string
  limits: TimeLimits
}

/** `ProjectRole` wire names (f12 §1 R7). */
export type ProjectRole = 'Manager' | 'Member'

/** `ProjectListItemRes` — `GET projects` (f12 §3). */
export interface ProjectListItem {
  id: number
  name: string
  description: string | null
  myRole: ProjectRole
  memberCount: number
  openTaskCount: number
  createdAt: string
}

/** `ProjectRes` — `GET projects/{id}` (f12 §3). `myPermissions` replaces the token's permission strings for gating inside a project. */
export interface Project {
  id: number
  name: string
  description: string | null
  version: string
  myRole: ProjectRole
  myPermissions: string[]
  memberCount: number
  createdAt: string
}

/** `ProjectMemberRes` — `GET projects/{id}/members` (f12 §3). */
export interface ProjectMember {
  userId: number
  userName: string
  displayName: string | null
  avatarUrl: string | null
  role: ProjectRole
  isActive: boolean
  addedAt: string
}

/** `ProjectMemberCandidateRes` — `GET projects/{id}/member-candidates` (no role or account state, by design). */
export interface ProjectMemberCandidate {
  id: number
  userName: string
  displayName: string | null
  avatarUrl: string | null
}

/** `ProjectMemberRemovedRes` — what the removal cascade changed (R11); ids only. */
export interface ProjectMemberRemoved {
  unassignedTaskIds: number[]
  returnedToTodoTaskIds: number[]
  steppedOffReviewTaskIds: number[]
  projectVersion: string
}
