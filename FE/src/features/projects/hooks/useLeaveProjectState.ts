import type { Project } from '../../../api/types'
import { useProjectMembersQuery } from '../../../shared/hooks/useProjectMembersQuery'

/**
 * Whether "Leave project" may be used on a project (f12 R8, R10). A Manager is
 * blocked when they are the only one, which needs the member list; it is read
 * only when `enabled` (a Member never needs it). `ready` is false until the
 * answer is known, so the control stays disabled instead of offering a leave
 * the server would refuse with `Project.Members.LastManager` (the dialog still
 * handles that code).
 */
export function useLeaveProjectState(project: Pick<Project, 'id' | 'myRole'>, enabled: boolean) {
  const needsMembers = project.myRole === 'Manager'
  const membersQuery = useProjectMembersQuery(project.id, { enabled: enabled && needsMembers })
  const members = membersQuery.data ?? []
  const managerCount = members.filter((member) => member.role === 'Manager').length
  const ready = !needsMembers || membersQuery.isSuccess
  const isLastManager = needsMembers && membersQuery.isSuccess && managerCount <= 1

  return { ready, isLastManager, members }
}
