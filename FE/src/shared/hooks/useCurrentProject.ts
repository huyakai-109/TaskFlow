import { useContext } from 'react'

import { ProjectContext } from '../lib/projectContext'
import type { ProjectContextValue } from '../lib/projectContext'

/** The project the screen is inside, or `null` on a cross-project screen (My tasks, the bell, Accounts). */
export function useCurrentProject(): ProjectContextValue | null {
  return useContext(ProjectContext)
}

/**
 * Gate for an action inside a project, from `GET projects/{id}`'s
 * `myPermissions` (f12 §5), never from the token. Presentation only: the
 * server re-checks every request. With no project in scope nothing is
 * allowed.
 */
export function useProjectPermission(permission: string): boolean {
  const current = useContext(ProjectContext)
  return current?.project.myPermissions.includes(permission) ?? false
}

/**
 * The current project's id for a query that only makes sense inside one (the
 * board, Overdue, Team capacity, reports). Reaching it without a project in
 * scope is a wiring bug, not a runtime state, so it throws instead of
 * quietly asking for another project's data.
 */
export function useRequiredProjectId(): number {
  const current = useContext(ProjectContext)

  if (current === null) {
    throw new Error('This screen must be rendered inside a project (ProjectContext is missing).')
  }

  return current.projectId
}
