import { Navigate, useLocation } from 'react-router-dom'

import { useAuthSession } from '../shared/hooks/useAuthSession'
import { useProjectsQuery } from '../shared/hooks/useProjectsQuery'
import { readLastProjectId } from '../shared/lib/lastProject'

/**
 * Pre-F12 URLs (`/board`, `/overdue`, `/team-capacity`, `/reports...`) had no
 * project in them. They redirect to the same page of the last project used on
 * this device, or to the Projects page when there is none (or it is no longer
 * one of mine). The path after the legacy segment is kept, so `/reports/team`
 * becomes `/projects/7/reports/team`.
 */
export function LegacyProjectRedirect() {
  const location = useLocation()
  const { userId } = useAuthSession()
  const projectsQuery = useProjectsQuery()

  if (projectsQuery.isPending) {
    return (
      <p role="status" className="text-[length:var(--font-size-sm)] text-text-muted">
        Opening your project…
      </p>
    )
  }

  const lastId = readLastProjectId(userId)
  const isMine = lastId !== null && (projectsQuery.data ?? []).some((project) => project.id === lastId)

  if (!isMine) {
    return <Navigate to="/projects" replace />
  }

  return <Navigate to={`/projects/${lastId}${location.pathname}${location.search}`} replace />
}
