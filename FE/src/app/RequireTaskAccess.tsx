import { Navigate, Outlet } from 'react-router-dom'

import { useAuthSession } from '../shared/hooks/useAuthSession'
import { useIsAdmin } from '../shared/hooks/useIsAdmin'

/**
 * Layout route around every project-side screen (projects, board, my tasks,
 * task detail, reports, team capacity, overdue, settings). The Admin (f12 R2:
 * account administration only, never a project) is sent to `/accounts` instead
 * of mounting a page whose every request would be refused. Presentation only:
 * the server refuses these routes regardless.
 */
export function RequireTaskAccess() {
  const { permissions } = useAuthSession()
  const isAdmin = useIsAdmin()

  if (permissions.length === 0) {
    return (
      <p role="status" className="text-[length:var(--font-size-sm)] text-text-muted">
        Checking your session…
      </p>
    )
  }

  return isAdmin ? <Navigate to="/accounts" replace /> : <Outlet />
}
