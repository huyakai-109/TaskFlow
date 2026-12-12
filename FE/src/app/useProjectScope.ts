import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useMemo } from 'react'
import { useMatch } from 'react-router-dom'

import { useTaskQuery } from '../features/task-detail/hooks/useTaskQuery'
import { useAuthSession } from '../shared/hooks/useAuthSession'
import { useIsAdmin } from '../shared/hooks/useIsAdmin'
import { isProjectUnavailable, projectQueryKey, useProjectQuery } from '../shared/hooks/useProjectQuery'
import { clearLastProjectId, readLastProjectId, writeLastProjectId } from '../shared/lib/lastProject'
import type { ProjectContextValue } from '../shared/lib/projectContext'
import { subscribeJoinRefused } from '../shared/lib/presenceConnection'

export type ProjectScopeStatus =
  /** No project is involved (Projects page, My tasks, Profile, Accounts, or an Admin). */
  | 'none'
  | 'loading'
  | 'ready'
  /** Unknown, forbidden or removed project: rendered as the standard Not found page, never as "forbidden". */
  | 'notFound'
  /** A transport or server failure: the project may well exist, so say so and offer a retry. */
  | 'error'

export interface ProjectScope {
  status: ProjectScopeStatus
  value: ProjectContextValue | null
  /** The `:projectId` in the URL (or the task's project on `/tasks/:id`), even while it is still loading. */
  projectId: number | null
  retry: () => void
}

function parseId(raw: string | undefined): number | null {
  if (raw === undefined) {
    return null
  }

  const parsed = Number(raw)
  return Number.isInteger(parsed) && parsed > 0 ? parsed : Number.NaN
}

/**
 * Decides which project the shell is in (f12 §11): the `:projectId` of a
 * `/projects/:projectId/...` URL, or, on `/tasks/:id`, the project the task
 * belongs to (the task decides its project). Loads it, provides it through
 * `ProjectContext`, and remembers it as the last used project once it is
 * known to be mine. An Admin never has one.
 */
export function useProjectScope(): ProjectScope {
  const queryClient = useQueryClient()
  const { userId } = useAuthSession()
  const isAdmin = useIsAdmin()
  const projectMatch = useMatch('/projects/:projectId/*')
  const taskMatch = useMatch('/tasks/:id')

  const urlProjectId = isAdmin ? null : parseId(projectMatch?.params.projectId)
  const taskId = isAdmin ? null : parseId(taskMatch?.params.id)

  const taskQuery = useTaskQuery(taskId === null ? Number.NaN : taskId)
  const taskProjectId = urlProjectId === null && taskId !== null ? (taskQuery.data?.projectId ?? null) : null
  const rawProjectId = urlProjectId ?? taskProjectId
  const projectId = rawProjectId !== null && Number.isNaN(rawProjectId) ? null : rawProjectId
  // Sticky project (shell mock v6): with no project and no task in the URL, the last used project
  // (if it is still mine) keeps the sidebar's project block and the New task / Search tools.
  const stickyId = !isAdmin && projectMatch === null && taskMatch === null ? readLastProjectId(userId) : null
  const effectiveId = projectId ?? stickyId
  const projectQuery = useProjectQuery(effectiveId)

  useEffect(() => {
    if (projectId === null) {
      return
    }

    // f12 R16: after a removal the hub refuses this project's rooms; re-check the project so the screen turns into Not found.
    return subscribeJoinRefused(() => {
      void queryClient.invalidateQueries({ queryKey: projectQueryKey(projectId) })
      void queryClient.invalidateQueries({ queryKey: ['projects'] })
    })
  }, [projectId, queryClient])

  const unavailable = projectQuery.isError && isProjectUnavailable(projectQuery.error)
  const project = projectQuery.data

  useEffect(() => {
    if (effectiveId === null) {
      return
    }

    if (unavailable) {
      clearLastProjectId(userId)
    } else if (projectId !== null && project !== undefined && project.id === projectId) {
      writeLastProjectId(userId, projectId)
    }
  }, [effectiveId, projectId, project, unavailable, userId])

  const value = useMemo<ProjectContextValue | null>(
    () =>
      project !== undefined && effectiveId !== null && project.id === effectiveId && !unavailable
        ? { projectId: effectiveId, project, sticky: projectId === null }
        : null,
    [project, effectiveId, projectId, unavailable],
  )

  let status: ProjectScopeStatus

  if (isAdmin || (projectMatch === null && taskMatch === null)) {
    status = 'none'
  } else if (urlProjectId !== null && Number.isNaN(urlProjectId)) {
    status = 'notFound'
  } else if (urlProjectId === null && taskId !== null) {
    // `/tasks/:id`: the task page owns its own loading and error states.
    if (Number.isNaN(taskId)) {
      status = 'none'
    } else if (taskQuery.isPending) {
      status = 'loading'
    } else if (taskProjectId === null) {
      status = 'none'
    } else {
      status = statusFromQuery()
    }
  } else {
    status = statusFromQuery()
  }

  function statusFromQuery(): ProjectScopeStatus {
    if (unavailable) return 'notFound'
    if (value !== null) return 'ready'
    if (projectQuery.isError) return 'error'
    return 'loading'
  }

  return { status, value, projectId, retry: () => void projectQuery.refetch() }
}
