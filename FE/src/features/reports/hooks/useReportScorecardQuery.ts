import { useQuery } from '@tanstack/react-query'

import { getScorecard } from '../../../api/reports'
import type { ReportGranularity } from '../../../api/types'
import { useRequiredProjectId } from '../../../shared/hooks/useCurrentProject'

export interface UseReportScorecardQueryParams {
  userId?: number
  from: string
  to: string
  granularity: ReportGranularity
}

/** `GET projects/{id}/reports/scorecard` — team scope when `userId` is absent (R1, enforced server-side). */
export function useReportScorecardQuery(params: UseReportScorecardQueryParams) {
  const projectId = useRequiredProjectId()
  const ready = params.from !== '' && params.to !== ''

  return useQuery({
    queryKey: ['reports', projectId, 'scorecard', params.userId ?? 'team', params.from, params.to, params.granularity],
    queryFn: ({ signal }) =>
      getScorecard({ projectId, userId: params.userId, from: params.from, to: params.to, granularity: params.granularity }, signal),
    enabled: ready,
  })
}
