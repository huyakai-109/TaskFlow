import { useMutation, useQueryClient } from '@tanstack/react-query'

import {
  addProjectMember,
  changeProjectMemberRole,
  createProject,
  removeProjectMember,
  updateProject,
} from '../../../api/projects'
import type { Project, ProjectRole } from '../../../api/types'
import { projectQueryKey } from '../../../shared/hooks/useProjectQuery'
import { PROJECTS_QUERY_KEY } from '../../../shared/hooks/useProjectsQuery'
import { projectMembersQueryKey } from '../../../shared/hooks/useUsersQuery'

/** `POST projects` — the new project is seeded into the cache so its board opens without a flash of "loading project". */
export function useCreateProjectMutation() {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: (input: Parameters<typeof createProject>[0]) => createProject(input),
    onSuccess: (project: Project) => {
      queryClient.setQueryData(projectQueryKey(project.id), project)
      void queryClient.invalidateQueries({ queryKey: PROJECTS_QUERY_KEY })
    },
  })
}

/**
 * After any membership write the project's `version` moved (R10) and the
 * member list, my project list (member counts) and every task view that the
 * R11 cascade may have touched are stale. A failed write refetches too, so the
 * next attempt carries the current `version`.
 */
function useRefreshProject(projectId: number) {
  const queryClient = useQueryClient()

  return (alsoTasks: boolean) => {
    void queryClient.invalidateQueries({ queryKey: projectQueryKey(projectId) })
    void queryClient.invalidateQueries({ queryKey: projectMembersQueryKey(projectId) })
    void queryClient.invalidateQueries({ queryKey: PROJECTS_QUERY_KEY })

    if (alsoTasks) {
      void queryClient.invalidateQueries({ queryKey: ['board'] })
      void queryClient.invalidateQueries({ queryKey: ['task'] })
      void queryClient.invalidateQueries({ queryKey: ['notifications'] })
    }
  }
}

export function useAddMemberMutation(projectId: number) {
  const refresh = useRefreshProject(projectId)

  return useMutation({
    mutationFn: ({ userId, role, version }: { userId: number; role: ProjectRole; version: string }) =>
      addProjectMember(projectId, userId, role, version),
    onSettled: () => refresh(false),
  })
}

export function useChangeMemberRoleMutation(projectId: number) {
  const refresh = useRefreshProject(projectId)

  return useMutation({
    mutationFn: ({ userId, role, version }: { userId: number; role: ProjectRole; version: string }) =>
      changeProjectMemberRole(projectId, userId, role, version),
    onSettled: () => refresh(false),
  })
}

export function useRemoveMemberMutation(projectId: number) {
  const refresh = useRefreshProject(projectId)

  return useMutation({
    mutationFn: ({ userId, version }: { userId: number; version: string }) => removeProjectMember(projectId, userId, version),
    onSettled: () => refresh(true),
  })
}

export function useUpdateProjectMutation(projectId: number) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: ({ name, description, version }: { name: string; description: string | null; version: string }) =>
      updateProject(projectId, name, description, version),
    onSuccess: (project: Project) => queryClient.setQueryData(projectQueryKey(projectId), project),
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: projectQueryKey(projectId) })
      void queryClient.invalidateQueries({ queryKey: PROJECTS_QUERY_KEY })
    },
  })
}
