import type { Project } from '../api/types'

export const MANAGER_PERMISSIONS = [
  'ViewTasks',
  'CreateTasks',
  'UpdateTasks',
  'MoveTasks',
  'AssignTasks',
  'ReviewTasks',
  'PlanTasks',
  'AssignAnyone',
  'DeleteTasks',
  'ReopenTasks',
  'ViewReports',
  'ExportReports',
  'ManageProjectMembers',
]

export const MEMBER_PERMISSIONS = ['ViewTasks', 'CreateTasks', 'UpdateTasks', 'MoveTasks', 'AssignTasks', 'ReviewTasks']

export function fakeProject(overrides: Partial<Project> = {}): Project {
  return {
    id: 1,
    name: 'Website Redesign',
    description: null,
    version: 'v1',
    myRole: 'Manager',
    myPermissions: MANAGER_PERMISSIONS,
    memberCount: 3,
    createdAt: '2026-01-01T00:00:00Z',
    ...overrides,
  }
}
