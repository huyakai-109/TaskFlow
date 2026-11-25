import { useQuery } from '@tanstack/react-query'

import { getTaskPage } from '../../api/tasks'
import { useHasPermission } from './useHasPermission'

/** `['board','review-queue']` sits under the `['board']` prefix on purpose (f11 R16) — every existing `invalidateQueries({ queryKey: ['board'] })` call (move, take/release review, reopen, …) also refreshes it. */
export const REVIEW_QUEUE_QUERY_KEY = ['board', 'review-queue'] as const

/**
 * The bell's pinned-row count (f11 R15/R16, SPEC §12.4) — `GET
 * /tasks?reviewQueue=true&start=1&length=1`'s own `pagination.totalItems`,
 * polled at the same 30s interval as the rest of the bell. Disabled for a
 * caller without `ReviewTasks` (the queue is empty for them server-side
 * anyway, R15, but there is no reason to poll it).
 */
export function useReviewQueueQuery() {
  const canReview = useHasPermission('ReviewTasks')

  return useQuery({
    queryKey: REVIEW_QUEUE_QUERY_KEY,
    queryFn: ({ signal }) => getTaskPage({ reviewQueue: true, start: 1, length: 1 }, signal),
    enabled: canReview,
    refetchInterval: 30_000,
  })
}

/**
 * My tasks' "Ready for you to review" (SPEC §12.3) — first 5 rows of the
 * same queue plus its real total, server-paged instead of filtering the
 * board cache. Same key prefix as `useReviewQueueQuery` so a `['board']`
 * invalidation refreshes both.
 */
export function useReviewQueueListQuery() {
  const canReview = useHasPermission('ReviewTasks')

  return useQuery({
    queryKey: [...REVIEW_QUEUE_QUERY_KEY, 'list'],
    queryFn: ({ signal }) => getTaskPage({ reviewQueue: true, start: 1, length: 5 }, signal),
    enabled: canReview,
    refetchInterval: 30_000,
  })
}
