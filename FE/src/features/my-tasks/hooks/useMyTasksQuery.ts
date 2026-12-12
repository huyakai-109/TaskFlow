import { useQuery } from '@tanstack/react-query'

import { getTaskPage } from '../../../api/tasks'
import type { TaskStatus } from '../../../api/types'

const MY_TASKS_PAGE_SIZE = 50

/**
 * My own tasks in one status across every project I belong to (f12 §4.4:
 * "My tasks … Aggregate over my projects, each row tagged with its
 * project"): `GET /tasks?assigneeId={me}&status=`, server-filtered, instead of
 * reading one project's board. Keyed under `['board', 'all']` so the existing
 * `['board']` invalidations after a move/assign/review also refresh it. The
 * server pages at 50; the caller says so when `pagination.totalItems` is
 * larger than what came back.
 */
export function useMyTasksQuery(status: TaskStatus, userId: number | null) {
  return useQuery({
    queryKey: ['board', 'all', 'my-tasks', status, userId],
    queryFn: ({ signal }) => getTaskPage({ status, assigneeId: userId ?? undefined, start: 1, length: MY_TASKS_PAGE_SIZE }, signal),
    enabled: userId !== null,
  })
}
