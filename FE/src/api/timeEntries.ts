import { request } from './client'
import type { ExecutionRes, PaginationResultRes, ResultRes, TimeEntry, TimeEntryKind, TimeSummary } from './types'

/** `GET /tasks/{taskId}/time-entries` (f11 endpoint 5) — newest first; `start` is the 1-based page number, as in `getTaskHistory`. */
export async function getTimeEntries(
  taskId: number,
  start = 1,
  length = 20,
  signal?: AbortSignal,
): Promise<PaginationResultRes<TimeEntry[]>> {
  return request<PaginationResultRes<TimeEntry[]>>(`/tasks/${taskId}/time-entries?start=${start}&length=${length}`, { signal })
}

/** `GET /tasks/{taskId}/time-summary` (endpoint 6): totals, per-person split, the caller's `canLog*` flags, `today` and the limits. */
export async function getTimeSummary(taskId: number, signal?: AbortSignal): Promise<TimeSummary> {
  const envelope = await request<ResultRes<TimeSummary>>(`/tasks/${taskId}/time-summary`, { signal })

  if (envelope.result == null) {
    throw new Error(`GET /tasks/${taskId}/time-summary returned no result`)
  }

  return envelope.result
}

export interface CreateTimeEntryInput {
  kind: TimeEntryKind
  /** The integer the duration parser produced; typed text never reaches the API (f11 R8a). */
  minutes: number
  workedOn: string
  note: string | null
}

/** `POST /tasks/{taskId}/time-entries` (endpoint 7). */
export async function createTimeEntry(taskId: number, input: CreateTimeEntryInput): Promise<TimeEntry> {
  const envelope = await request<ResultRes<TimeEntry>>(`/tasks/${taskId}/time-entries`, { method: 'POST', body: input })

  if (envelope.result == null) {
    throw new Error(`POST /tasks/${taskId}/time-entries returned no result`)
  }

  return envelope.result
}

export interface UpdateTimeEntryInput {
  minutes: number
  workedOn: string
  note: string | null
  version: string
}

/** `PUT /tasks/{taskId}/time-entries/{id}` (endpoint 8) — `kind` is immutable, so it is not sent. */
export async function updateTimeEntry(taskId: number, id: number, input: UpdateTimeEntryInput): Promise<TimeEntry> {
  const envelope = await request<ResultRes<TimeEntry>>(`/tasks/${taskId}/time-entries/${id}`, { method: 'PUT', body: input })

  if (envelope.result == null) {
    throw new Error(`PUT /tasks/${taskId}/time-entries/${id} returned no result`)
  }

  return envelope.result
}

/** `DELETE /tasks/{taskId}/time-entries/{id}?version=` (endpoint 9). */
export async function deleteTimeEntry(taskId: number, id: number, version: string): Promise<void> {
  await request<ExecutionRes>(`/tasks/${taskId}/time-entries/${id}?version=${encodeURIComponent(version)}`, { method: 'DELETE' })
}
