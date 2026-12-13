import { Navigate } from 'react-router-dom'

import { useCurrentProject } from '../shared/hooks/useCurrentProject'

/**
 * `/projects/:projectId/reports` → `reports/team` with `ViewReports` in that
 * project, otherwise `reports/me` (`docs/design/SPEC.md` §11.1). The decision
 * reads `myPermissions` from `GET projects/{id}` (f12 §5), and the route only
 * renders once that project has loaded (`AppLayout`), so it is never made on an
 * incomplete project.
 */
export function ReportsIndexRedirect() {
  const current = useCurrentProject()

  if (current === null) {
    return (
      <p role="status" className="text-[length:var(--font-size-sm)] text-text-muted">
        Checking your access…
      </p>
    )
  }

  const canViewReports = current.project.myPermissions.includes('ViewReports')
  return <Navigate to={`/projects/${current.projectId}/reports/${canViewReports ? 'team' : 'me'}`} replace />
}
