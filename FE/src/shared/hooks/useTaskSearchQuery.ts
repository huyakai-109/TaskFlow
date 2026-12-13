import { useQuery } from '@tanstack/react-query'

import { ApiError } from '../../api/client'
import { searchProjectTasks } from '../../api/tasks'

export const TASK_SEARCH_LIMIT = 5

export function taskSearchQueryKey(projectId: number, term: string) {
  return ['task-search', projectId, term] as const
}

/**
 * `GET projects/{id}/tasks/search` for the topbar. Runs only with a project and a
 * term the caller has already debounced and length-checked. React Query hands
 * the request its abort signal and cancels it when the term changes, so a slow
 * answer for an old term never lands. A business failure (not a member, no
 * `ViewTasks`) is final and not retried.
 */
export function useTaskSearchQuery(projectId: number | null, term: string, enabled: boolean) {
  return useQuery({
    queryKey: taskSearchQueryKey(projectId ?? 0, term),
    queryFn: ({ signal }) => searchProjectTasks(projectId as number, term, TASK_SEARCH_LIMIT, signal),
    enabled: enabled && projectId !== null && term.length > 0,
    retry: (failureCount, error) => !(error instanceof ApiError) && failureCount < 1,
    staleTime: 15_000,
  })
}
