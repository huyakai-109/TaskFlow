import { useQuery } from '@tanstack/react-query'

import { ApiError } from '../../api/client'
import { getProject } from '../../api/projects'

export function projectQueryKey(projectId: number) {
  return ['project', projectId] as const
}

/**
 * `GET projects/{id}`: the project's name, my role, `myPermissions` and the
 * concurrency `version` that every membership write must carry. A business
 * failure (not found, not a member, forbidden) is final, so it is not retried;
 * only a transport failure is.
 */
export function useProjectQuery(projectId: number | null) {
  return useQuery({
    queryKey: projectQueryKey(projectId ?? 0),
    queryFn: ({ signal }) => getProject(projectId as number, signal),
    enabled: projectId !== null,
    retry: (failureCount, error) => !(error instanceof ApiError) && failureCount < 1,
  })
}

/** A response that means "this project is not available to you": the not-found code, or a 403 (never revealed to be different, R14). */
export function isProjectUnavailable(error: unknown): boolean {
  if (!(error instanceof ApiError)) {
    return false
  }

  return (
    error.status === 403 ||
    (error.errorCode !== null && (error.errorCode.endsWith('.NotFound') || error.errorCode === 'Project.Access.Forbidden'))
  )
}
