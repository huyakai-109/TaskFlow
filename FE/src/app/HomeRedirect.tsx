import { Navigate } from 'react-router-dom'

import { useAuthSession } from '../shared/hooks/useAuthSession'
import { useHasPermission } from '../shared/hooks/useHasPermission'

/**
 * `/` -> `/board` for anyone with `ViewTasks`, `/accounts` for a session that
 * has none (the Admin, who after f12 holds account administration only).
 * Gated on the token's permissions, never a role string. Waits for a
 * non-empty permission set, same as `ReportsIndexRedirect`, so the decision is
 * never made on an incomplete session.
 */
export function HomeRedirect() {
  const { status, permissions } = useAuthSession()
  const canViewTasks = useHasPermission('ViewTasks')

  if (status !== 'authenticated' || permissions.length === 0) {
    return (
      <p role="status" className="text-[length:var(--font-size-sm)] text-text-muted">
        Checking your session…
      </p>
    )
  }

  return <Navigate to={canViewTasks ? '/board' : '/accounts'} replace />
}
