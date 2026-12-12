import { useQueries } from '@tanstack/react-query'

import { getProjectMembers } from '../../api/projects'
import type { ProjectMember, UserListItem } from '../../api/types'

import { useCurrentProject } from './useCurrentProject'
import { useProjectsQuery } from './useProjectsQuery'

export function projectMembersQueryKey(projectId: number) {
  return ['project', projectId, 'members'] as const
}

function toUserListItem(member: ProjectMember): UserListItem {
  return {
    id: member.userId,
    userName: member.userName,
    role: member.role,
    displayName: member.displayName,
    avatarUrl: member.avatarUrl,
    isActive: member.isActive,
  }
}

/**
 * The roster behind every name, avatar and assignee picker (f12 §5 "User
 * directory / pickers"): `GET /users` is gone, so this reads
 * `projects/{id}/members`.
 *
 * - Inside a project (or with an explicit `projectId`, as task detail passes
 *   the task's own project) it is that project's members only, so a picker
 *   can never offer someone from outside it (R19).
 * - On a cross-project screen (My tasks, the bell) there is no single
 *   project, so it is the union of the members of every project I belong to,
 *   used only to resolve names and avatars of rows I can already see.
 *
 * Each project's members are cached under `['project', id, 'members']`.
 */
export function useUsersQuery(options: { enabled?: boolean; projectId?: number } = {}) {
  const current = useCurrentProject()
  // A sticky project (last used, shown on Home) is not the screen's project: Home screens resolve names across all my projects.
  const screenProjectId = current !== null && current.sticky !== true ? current.projectId : undefined
  const projectId = options.projectId ?? screenProjectId
  const enabled = options.enabled ?? true
  const projectsQuery = useProjectsQuery({ enabled: enabled && projectId === undefined })

  const projectIds = projectId !== undefined ? [projectId] : (projectsQuery.data ?? []).map((project) => project.id)

  const members = useQueries({
    queries: projectIds.map((id) => ({
      queryKey: projectMembersQueryKey(id),
      queryFn: ({ signal }: { signal: AbortSignal }) => getProjectMembers(id, signal),
      enabled,
    })),
    combine: (results) => ({
      data: results.map((result) => result.data),
      isPending: results.some((result) => result.isPending && result.fetchStatus !== 'idle'),
      isError: results.length > 0 && results.every((result) => result.isError),
    }),
  })

  const waitingForProjects = projectId === undefined && enabled && projectsQuery.isPending
  const byId = new Map<number, UserListItem>()

  for (const list of members.data) {
    for (const member of list ?? []) {
      if (!byId.has(member.userId)) {
        byId.set(member.userId, toUserListItem(member))
      }
    }
  }

  const loaded = members.data.some((list) => list !== undefined) || (projectIds.length === 0 && !waitingForProjects && enabled)

  return {
    data: loaded ? [...byId.values()] : undefined,
    isPending: waitingForProjects || members.isPending,
    isError: members.isError || (projectId === undefined && projectsQuery.isError),
    isSuccess: loaded && !members.isPending,
  }
}
