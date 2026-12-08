import { useQuery } from '@tanstack/react-query'

import { getTimeSummary } from '../../../api/timeEntries'

/** Totals, per-person split, the caller's `canLogWork`/`canLogReview`, `today` and `limits` (f11 endpoint 6). */
export function useTimeSummaryQuery(taskId: number) {
  return useQuery({
    queryKey: ['task', taskId, 'time-summary'],
    queryFn: ({ signal }) => getTimeSummary(taskId, signal),
    enabled: Number.isFinite(taskId),
  })
}
