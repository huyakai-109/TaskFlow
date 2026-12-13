import { useInfiniteQuery } from '@tanstack/react-query'

import { getTaskPage } from '../../../api/tasks'
import type { BoardSort, PaginationResultRes, TaskSummary } from '../../../api/types'
import { useRequiredProjectId } from '../../../shared/hooks/useCurrentProject'

/** Rows per page of the List view; the server caps a page at 100. */
export const LIST_PAGE_SIZE = 50

/**
 * The Board's List view: one flat list of the project's tasks, ordered by the
 * server's `sort` across every status (`GET projects/{id}/tasks` with no
 * `status`), page by page. `start` is the 1-based page number (the API's
 * `Pagination` vocabulary). Keyed under the `['board']` prefix so every
 * mutation that already invalidates the board refreshes the loaded pages, and
 * `sort` is part of the key so a new order starts a new, correctly ordered
 * sequence instead of continuing pages fetched under the old one.
 */
export function useProjectTaskListQuery(sort: BoardSort) {
  const projectId = useRequiredProjectId()

  return useInfiniteQuery<PaginationResultRes<TaskSummary[]>>({
    queryKey: ['board', projectId, 'list', sort],
    queryFn: ({ pageParam, signal }) => getTaskPage({ projectId, start: pageParam as number, length: LIST_PAGE_SIZE, sort }, signal),
    initialPageParam: 1,
    getNextPageParam: (lastPage) => {
      const pagination = lastPage.pagination

      if (pagination == null || pagination.pageNumber >= pagination.totalPages) {
        return undefined
      }

      return pagination.pageNumber + 1
    },
  })
}
