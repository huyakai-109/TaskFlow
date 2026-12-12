import { useQuery } from '@tanstack/react-query'

import { getProjectMembers } from '../../api/projects'

import { projectMembersQueryKey } from './useUsersQuery'

/** `GET projects/{id}/members` — the Members page's own list (the same cache entry the rosters read). */
export function useProjectMembersQuery(projectId: number, options: { enabled?: boolean } = {}) {
  return useQuery({
    queryKey: projectMembersQueryKey(projectId),
    queryFn: ({ signal }) => getProjectMembers(projectId, signal),
    enabled: options.enabled ?? true,
  })
}
