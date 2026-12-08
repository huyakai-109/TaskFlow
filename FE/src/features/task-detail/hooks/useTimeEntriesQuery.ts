import { useInfiniteQuery } from '@tanstack/react-query'

import { getTimeEntries } from '../../../api/timeEntries'

const PAGE_SIZE = 20

/** Newest-first entries, 20 per page; `fetchNextPage` backs the panel's "Show more" (f11 endpoint 5). */
export function useTimeEntriesQuery(taskId: number) {
  return useInfiniteQuery({
    queryKey: ['task', taskId, 'time-entries'],
    queryFn: ({ pageParam, signal }) => getTimeEntries(taskId, pageParam, PAGE_SIZE, signal),
    initialPageParam: 1,
    getNextPageParam: (lastPage) => {
      const pagination = lastPage.pagination
      return pagination != null && pagination.pageNumber < pagination.totalPages ? pagination.pageNumber + 1 : undefined
    },
    enabled: Number.isFinite(taskId),
  })
}
