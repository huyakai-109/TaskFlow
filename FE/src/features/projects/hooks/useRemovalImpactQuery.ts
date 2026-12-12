import { useQueries } from '@tanstack/react-query'

import { getTaskPage } from '../../../api/tasks'

export interface RemovalImpact {
  /** Held by the member in Backlog or Todo: unassigned. */
  unassigned: number
  /** Held in InProgress: back to Todo, unassigned. */
  inProgressToTodo: number
  /** Held in Review: back to Todo, unassigned (a reviewer, if any, is released first). */
  reviewHeldToTodo: number
  /** Being reviewed by the member (not held by them): reviewer released, the task stays in Review. */
  reviewsReleased: number
}

/**
 * What removing (or leaving) will do to this person's open work in this
 * project, counted **before** the request (f12 §1 R11, approved mock section
 * 6): the server only reports task ids after the fact. Each count is one
 * `GET projects/{id}/tasks` (the existing list with its `assigneeId` /
 * `reviewerId` / `status` filters) with `length=1`, read from
 * `pagination.totalItems`, so it is exact no matter how many tasks there are
 * and never walks a page. `Done` tasks are untouched by the cascade and are
 * not counted.
 */
export function useRemovalImpactQuery(projectId: number, userId: number) {
  const assigned = (status: 'Backlog' | 'Todo' | 'InProgress' | 'Review') => ({
    queryKey: ['project', projectId, 'removal-impact', userId, 'assignee', status],
    queryFn: ({ signal }: { signal: AbortSignal }) =>
      getTaskPage({ projectId, assigneeId: userId, status, start: 1, length: 1 }, signal),
    // The counts must reflect now, not a cached view from earlier in the session.
    staleTime: 0,
    gcTime: 0,
  })

  const results = useQueries({
    queries: [
      assigned('Backlog'),
      assigned('Todo'),
      assigned('InProgress'),
      assigned('Review'),
      {
        queryKey: ['project', projectId, 'removal-impact', userId, 'reviewer'],
        queryFn: ({ signal }: { signal: AbortSignal }) =>
          getTaskPage({ projectId, reviewerId: userId, status: 'Review', start: 1, length: 1 }, signal),
        staleTime: 0,
        gcTime: 0,
      },
    ],
  })

  const total = (index: number) => results[index].data?.pagination?.totalItems ?? 0
  const isPending = results.some((result) => result.isPending)
  const isError = results.some((result) => result.isError)
  const error = results.find((result) => result.isError)?.error ?? null

  const impact: RemovalImpact | null = isPending || isError
    ? null
    : {
        unassigned: total(0) + total(1),
        inProgressToTodo: total(2),
        reviewHeldToTodo: total(3),
        reviewsReleased: total(4),
      }

  return {
    impact,
    isPending,
    isError,
    error,
    refetch: () => results.forEach((result) => void result.refetch()),
  }
}
