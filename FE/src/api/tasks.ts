import { request } from './client'
import type {
  Board,
  BoardSort,
  PaginationResultRes,
  ResultRes,
  TaskDetail,
  TaskHistoryEntry,
  TaskPriority,
  TaskSearchItem,
  TaskStatus,
  TaskSummary,
} from './types'

/**
 * Body of `POST /tasks` (`TaskCreateReq`). `priority`, `dueDate` and
 * `assigneeId` are optional (Revision R2 "Create rules") — a caller without
 * `PlanTasks` must **omit** `priority`/`dueDate` entirely (the server
 * refuses with `Task.Create.PlanningNotPermitted` if either is present, it
 * never silently drops them), and a caller without `AssignAnyone` must omit
 * `assigneeId` or send their own id. `JSON.stringify` drops an `undefined`
 * property, so the client's own omission is what keeps the request shaped
 * correctly — never send `priority: 'Normal'`/`dueDate: null` "to be safe".
 */
export interface CreateTaskInput {
  title: string
  description: string | null
  priority?: TaskPriority
  /** `yyyy-MM-dd`, or null for no due date; omit the key to leave it out entirely. */
  dueDate?: string | null
  assigneeId?: number | null
}

/**
 * `GET /tasks/board?sort=` (`docs/features/f01-workflow.md` T5 #3, `sort`
 * added by f10-read-models-and-sort.md §1). Always returns all five columns,
 * in lifecycle order, even when empty — the client never has to invent a
 * missing column. `sort` defaults to `priority` (F03's own rule, unchanged
 * when omitted); `Done` ignores whatever value is sent, server-side.
 */
export async function getBoard(projectId: number, sort: BoardSort = 'priority', signal?: AbortSignal): Promise<Board> {
  const envelope = await request<ResultRes<Board>>(`/projects/${projectId}/tasks/board?sort=${sort}`, { signal })
  return envelope.result ?? { columns: [] }
}

/**
 * `GET /tasks?status=&start=&length=&sort=&reviewQueue=&reviewerId=` (T5 #4,
 * `reviewQueue`/`reviewerId` additive per f11 "Endpoints" #4). `length` must
 * equal the board's `pagination.pageSize` for that column so the page
 * continues exactly where the board's page 1 ended (F03 AC15); `sort` must
 * be the same value the board's own page 1 was fetched with, or the two
 * pages would not agree on order (f10 §1). `status` is optional so the
 * review queue (`reviewQueue: true`, f11 R15) can be read without one — a
 * `status` other than `Review` sent alongside `reviewQueue: true` comes back
 * empty, server-side (f11 AC20).
 */
export interface GetTaskPageOptions {
  /**
   * f12 §3: with a project the read is `GET projects/{id}/tasks` (one
   * project); without one it is `GET tasks`, the aggregate over every project
   * the caller belongs to (My tasks, the review queue).
   */
  projectId?: number
  status?: TaskStatus
  start: number
  length: number
  sort?: BoardSort
  reviewQueue?: boolean
  reviewerId?: number
  assigneeId?: number
}

export async function getTaskPage(
  options: GetTaskPageOptions,
  signal?: AbortSignal,
): Promise<PaginationResultRes<TaskSummary[]>> {
  const params = new URLSearchParams({
    start: String(options.start),
    length: String(options.length),
    sort: options.sort ?? 'priority',
  })

  if (options.status !== undefined) {
    params.set('status', options.status)
  }

  if (options.reviewQueue !== undefined) {
    params.set('reviewQueue', String(options.reviewQueue))
  }

  if (options.reviewerId !== undefined) {
    params.set('reviewerId', String(options.reviewerId))
  }

  if (options.assigneeId !== undefined) {
    params.set('assigneeId', String(options.assigneeId))
  }

  return request<PaginationResultRes<TaskSummary[]>>(`${tasksCollectionPath(options.projectId)}?${params.toString()}`, { signal })
}

function tasksCollectionPath(projectId: number | undefined): string {
  return projectId === undefined ? '/tasks' : `/projects/${projectId}/tasks`
}

/**
 * `GET /tasks?isOverdue=true&start=&length=` (F05 T8/T9) — the Overdue view's
 * read. Same shape as `getTaskPage`, filtered to `isOverdue=true` instead of
 * a `status`; server order is priority then earliest due date, unchanged.
 */
/** `GET projects/{id}/tasks/search`: one project's tasks by title or `#id`, best matches first. The topbar asks for 5. */
export async function searchProjectTasks(projectId: number, q: string, limit: number, signal?: AbortSignal): Promise<TaskSearchItem[]> {
  const params = new URLSearchParams({ q, limit: String(limit) })
  const envelope = await request<ResultRes<TaskSearchItem[]>>(`/projects/${projectId}/tasks/search?${params.toString()}`, { signal })
  return envelope.result ?? []
}

export async function getOverdueTasks(
  projectId: number,
  start: number,
  length: number,
  signal?: AbortSignal,
): Promise<PaginationResultRes<TaskSummary[]>> {
  return request<PaginationResultRes<TaskSummary[]>>(`${tasksCollectionPath(projectId)}?isOverdue=true&start=${start}&length=${length}`, {
    signal,
  })
}

/**
 * `GET /tasks?isOverdue=false&start=&length=` — the Overdue view's "Due
 * today, not overdue yet" group (`docs/design/COMING-SOON.md` A10, built
 * this session). Same shape as `getOverdueTasks`; the caller filters the
 * (not-yet-overdue) results down to `dueDate` = today client-side, since
 * there is no dedicated due-date filter.
 */
export async function getNonOverdueTasks(
  projectId: number,
  start: number,
  length: number,
  signal?: AbortSignal,
): Promise<PaginationResultRes<TaskSummary[]>> {
  return request<PaginationResultRes<TaskSummary[]>>(`${tasksCollectionPath(projectId)}?isOverdue=false&start=${start}&length=${length}`, {
    signal,
  })
}

/** `GET /tasks/{id}` (T5 #2) — the task detail screen's read. */
export async function getTask(id: number, signal?: AbortSignal): Promise<TaskDetail> {
  const envelope = await request<ResultRes<TaskDetail>>(`/tasks/${id}`, { signal })

  if (envelope.result == null) {
    throw new Error(`Task ${id} was not returned`)
  }

  return envelope.result
}

/**
 * `PUT /tasks/{id}/status` (T5 #9) — the board's drag-and-drop move. `version`
 * is the concurrency token the client last rendered; a mismatch comes back as
 * `Task.Move.Conflict` (AC30).
 */
export async function moveTask(id: number, status: TaskStatus, version: string): Promise<TaskDetail> {
  const envelope = await request<ResultRes<TaskDetail>>(`/tasks/${id}/status`, {
    method: 'PUT',
    body: { status, version },
  })

  if (envelope.result == null) {
    throw new Error(`Move of task ${id} returned no task`)
  }

  return envelope.result
}

/** `PUT /tasks/{id}/reopen` (T5 #10) — `Done → Review`, Manager/Admin only, requires a reason (F01 D6). */
export async function reopenTask(id: number, reason: string, version: string): Promise<TaskDetail> {
  const envelope = await request<ResultRes<TaskDetail>>(`/tasks/${id}/reopen`, {
    method: 'PUT',
    body: { reason, version },
  })

  if (envelope.result == null) {
    throw new Error(`Reopen of task ${id} returned no task`)
  }

  return envelope.result
}

/** `POST projects/{projectId}/tasks` (T5 #1, f12 §3) — new tasks always start in Backlog (server-decided). */
export async function createTask(projectId: number, input: CreateTaskInput): Promise<TaskDetail> {
  const envelope = await request<ResultRes<TaskDetail>>(`/projects/${projectId}/tasks`, {
    method: 'POST',
    body: input,
  })

  if (envelope.result == null) {
    throw new Error('Create task returned no task')
  }

  return envelope.result
}

/** `PUT /tasks/{id}` (T5 #5) — title/description only; no history entry (F04 scope). */
export async function updateTask(id: number, title: string, description: string | null, version: string): Promise<TaskDetail> {
  const envelope = await request<ResultRes<TaskDetail>>(`/tasks/${id}`, {
    method: 'PUT',
    body: { title, description, version },
  })

  if (envelope.result == null) {
    throw new Error(`Update of task ${id} returned no task`)
  }

  return envelope.result
}

/** `PUT /tasks/{id}/priority` (T5 #6). */
export async function updateTaskPriority(id: number, priority: TaskPriority, version: string): Promise<TaskDetail> {
  const envelope = await request<ResultRes<TaskDetail>>(`/tasks/${id}/priority`, {
    method: 'PUT',
    body: { priority, version },
  })

  if (envelope.result == null) {
    throw new Error(`Update priority of task ${id} returned no task`)
  }

  return envelope.result
}

/** `PUT /tasks/{id}/due-date` (T5 #7) — an explicit `null` clears the due date. */
export async function updateTaskDueDate(id: number, dueDate: string | null, version: string): Promise<TaskDetail> {
  const envelope = await request<ResultRes<TaskDetail>>(`/tasks/${id}/due-date`, {
    method: 'PUT',
    body: { dueDate, version },
  })

  if (envelope.result == null) {
    throw new Error(`Update due date of task ${id} returned no task`)
  }

  return envelope.result
}

/** `PUT /tasks/{id}/assignee` (T5 #8) — `assigneeId: null` unassigns. */
export async function assignTask(id: number, assigneeId: number | null, version: string): Promise<TaskDetail> {
  const envelope = await request<ResultRes<TaskDetail>>(`/tasks/${id}/assignee`, {
    method: 'PUT',
    body: { assigneeId, version },
  })

  if (envelope.result == null) {
    throw new Error(`Assign of task ${id} returned no task`)
  }

  return envelope.result
}

/**
 * `PUT /tasks/{id}/take-review` (f11 "Endpoints" #1, R1) — the caller becomes
 * the task's reviewer; `ReviewTasks` policy, 403 for anyone without it.
 */
export async function takeReview(id: number, version: string): Promise<TaskDetail> {
  const envelope = await request<ResultRes<TaskDetail>>(`/tasks/${id}/take-review`, {
    method: 'PUT',
    body: { version },
  })

  if (envelope.result == null) {
    throw new Error(`Take review of task ${id} returned no task`)
  }

  return envelope.result
}

/**
 * `PUT /tasks/{id}/step-off-review` (f11 "Endpoints" #2, R3; A1 renames the
 * route from `release-review`) — `reason` is optional for the current
 * reviewer stepping off their own review (only before they finish it;
 * `AlreadyFinished` otherwise), required (checked server-side) for a
 * Manager/Admin stepping someone else's off, finished or not.
 */
export async function stepOffReview(id: number, version: string, reason?: string): Promise<TaskDetail> {
  const envelope = await request<ResultRes<TaskDetail>>(`/tasks/${id}/step-off-review`, {
    method: 'PUT',
    body: { version, reason: reason ?? null },
  })

  if (envelope.result == null) {
    throw new Error(`Step off review of task ${id} returned no task`)
  }

  return envelope.result
}

/**
 * `PUT /tasks/{id}/finish-review` (f11 "Endpoints" #2a, R1a, A1) — the
 * current reviewer records their review as complete; the task stays in
 * Review and the holder is notified they can mark it Done.
 */
export async function finishReview(id: number, version: string): Promise<TaskDetail> {
  const envelope = await request<ResultRes<TaskDetail>>(`/tasks/${id}/finish-review`, {
    method: 'PUT',
    body: { version },
  })

  if (envelope.result == null) {
    throw new Error(`Finish review of task ${id} returned no task`)
  }

  return envelope.result
}

/** `GET /tasks/{taskId}/history` (T5 #12) — oldest first, per the endpoint's contract. */
export async function getTaskHistory(
  taskId: number,
  start = 1,
  length = 100,
  signal?: AbortSignal,
): Promise<PaginationResultRes<TaskHistoryEntry[]>> {
  return request<PaginationResultRes<TaskHistoryEntry[]>>(`/tasks/${taskId}/history?start=${start}&length=${length}`, {
    signal,
  })
}
