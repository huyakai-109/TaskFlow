import type { ReactNode } from 'react'
import { Navigate } from 'react-router-dom'

import { NotFoundPage } from '../features/not-found/NotFoundPage'
import { useCurrentProject, useProjectPermission } from '../shared/hooks/useCurrentProject'

interface RequireProjectPermissionProps {
  permission: string
  children: ReactNode
  /** Where a caller without the permission goes instead of the Not found page (the project's board, `replace`d, no error page). */
  redirectToBoard?: boolean
}

/**
 * A route-level gate on a permission **inside the current project** (from
 * `GET projects/{id}`'s `myPermissions`, f12 §5), as `RequirePermission` is for
 * the system claims. Without it the route renders the same Not found a missing
 * route gets, never a visible "forbidden" page; with `redirectToBoard` (project
 * settings, Members) it sends them to the board instead. Presentation only; the
 * server re-checks every request.
 */
export function RequireProjectPermission({ permission, children, redirectToBoard = false }: RequireProjectPermissionProps) {
  const allowed = useProjectPermission(permission)
  const current = useCurrentProject()

  if (allowed) {
    return children
  }

  if (redirectToBoard && current !== null) {
    return <Navigate to={`/projects/${current.projectId}/board`} replace />
  }

  return <NotFoundPage />
}
