import { Navigate } from 'react-router-dom'

import { useAuthSession } from '../shared/hooks/useAuthSession'
import { useIsAdmin } from '../shared/hooks/useIsAdmin'
import { useProjectsQuery } from '../shared/hooks/useProjectsQuery'
import { readLastProjectId } from '../shared/lib/lastProject'

/**
 * The landing redirect (f12 §11): `/accounts` for the Admin; for everyone else
 * the board of the last project used on this device if it is still one of mine,
 * otherwise the Projects page (which is also the empty state for a user with no
 * project). Waits for a non-empty permission set (every authenticated session
 * holds at least one) and for the project list, so the decision is never made
 * on incomplete data. Gated on the token's claims, never a role string.
 */
export function HomeRedirect() {
  const { status, permissions, userId } = useAuthSession()
  const isAdmin = useIsAdmin()
  const projectsQuery = useProjectsQuery({ enabled: !isAdmin })

  if (status !== 'authenticated' || permissions.length === 0) {
    return (
      <p role="status" className="text-[length:var(--font-size-sm)] text-text-muted">
        Checking your session…
      </p>
    )
  }

  if (isAdmin) {
    return <Navigate to="/accounts" replace />
  }

  if (projectsQuery.isPending) {
    return (
      <p role="status" className="text-[length:var(--font-size-sm)] text-text-muted">
        Opening your projects…
      </p>
    )
  }

  const lastId = readLastProjectId(userId)
  const target = lastId !== null && (projectsQuery.data ?? []).some((project) => project.id === lastId) ? `/projects/${lastId}/board` : '/projects'

  return <Navigate to={target} replace />
}
