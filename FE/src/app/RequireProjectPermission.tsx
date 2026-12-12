import type { ReactNode } from 'react'

import { NotFoundPage } from '../features/not-found/NotFoundPage'
import { useProjectPermission } from '../shared/hooks/useCurrentProject'

interface RequireProjectPermissionProps {
  permission: string
  children: ReactNode
}

/**
 * A route-level gate on a permission **inside the current project** (from
 * `GET projects/{id}`'s `myPermissions`, f12 §5), as `RequirePermission` is for
 * the system claims. Without it the route renders the same Not found a missing
 * route gets, never a visible "forbidden" page. Presentation only; the server
 * re-checks every request.
 */
export function RequireProjectPermission({ permission, children }: RequireProjectPermissionProps) {
  const allowed = useProjectPermission(permission)
  return allowed ? children : <NotFoundPage />
}
