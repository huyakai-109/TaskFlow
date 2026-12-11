import { Navigate, Outlet } from 'react-router-dom'

import { useAuthSession } from '../shared/hooks/useAuthSession'
import { useHasPermission } from '../shared/hooks/useHasPermission'

/**
 * Layout route around every task-side screen (board, my tasks, task detail,
 * reports, team capacity, overdue). A session without `ViewTasks` (the Admin,
 * f12) is sent to `/accounts` instead of mounting a page whose every request
 * would 403. Presentation only: the server refuses these routes regardless.
 */
export function RequireTaskAccess() {
  const { permissions } = useAuthSession()
  const canViewTasks = useHasPermission('ViewTasks')

  if (permissions.length === 0) {
    return (
      <p role="status" className="text-[length:var(--font-size-sm)] text-text-muted">
        Checking your session…
      </p>
    )
  }

  return canViewTasks ? <Outlet /> : <Navigate to="/accounts" replace />
}
