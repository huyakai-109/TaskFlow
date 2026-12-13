import { useQuery } from '@tanstack/react-query'

import { getTaskPage } from '../../../api/tasks'

const MY_REVIEWS_PAGE_SIZE = 50

/**
 * "Your reviews" (SPEC §12.3, new) — `GET /tasks?status=Review&reviewerId={me}`.
 * f12: cross-project (no `projectId`), the aggregate over my projects. Keyed under the `['board']` prefix, same reasoning as `useOverdueTasksQuery`:
 * every existing move/take-review/release-review invalidation also refreshes
 * this list. Single-feature use (My tasks only), so it lives here rather than
 * `shared/hooks/` (extracted at the second use, `coding-standards.md` §2).
 */
export function useMyReviewsQuery(userId: number | null, projectId: number | null = null) {
  return useQuery({
    queryKey: ['board', 'all', 'my-reviews', userId, projectId],
    queryFn: ({ signal }) =>
      getTaskPage({ projectId: projectId ?? undefined, status: 'Review', reviewerId: userId ?? undefined, start: 1, length: MY_REVIEWS_PAGE_SIZE }, signal),
    enabled: userId !== null,
  })
}
