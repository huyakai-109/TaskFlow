import { useQuery } from '@tanstack/react-query'

import { getBoard } from '../../api/tasks'
import type { BoardSort } from '../../api/types'

import { useCurrentProject } from './useCurrentProject'

/**
 * Moved to `shared/` (from `features/board/`) at its second use — `features/my-tasks` reads the same board data, and a feature may not import another feature (`frontend.md` import direction).
 *
 * `sort` (f10-read-models-and-sort.md §1) is part of the query key: switching
 * it is a different server order, so it must be a different cache entry, not
 * a client-side re-sort of whatever happens to be cached under `priority`.
 *
 * f12: the board is one project's (`projects/{id}/tasks/board`). `projectId`
 * is the key's second element, so switching project is a different cache
 * entry and never shows another project's cards; the `['board']` prefix
 * invalidations everywhere still reach it.
 */
export function useBoardQuery(sort: BoardSort = 'priority') {
  // Soft, not `useRequiredProjectId`: task detail reads this for J/K stepping and can
  // render (with its own error state) before the task's project is known.
  const projectId = useCurrentProject()?.projectId ?? null

  return useQuery({
    queryKey: ['board', projectId, sort],
    queryFn: ({ signal }) => getBoard(projectId as number, sort, signal),
    enabled: projectId !== null,
  })
}
