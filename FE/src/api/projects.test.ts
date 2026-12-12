import { afterEach, describe, expect, it, vi } from 'vitest'

const { request } = vi.hoisted(() => ({ request: vi.fn() }))

vi.mock('./client', () => ({ request }))

import { addProjectMember, changeProjectMemberRole, createProject, getMemberCandidates, getProject, getProjectMembers, getProjects, removeProjectMember, updateProject } from './projects'
import { getBoard, getOverdueTasks, getTaskPage, createTask } from './tasks'
import { getScorecard } from './reports'

afterEach(() => vi.clearAllMocks())

describe('projects endpoints (f12 §3)', () => {
  it('reads my projects, one project, and its members', async () => {
    request.mockResolvedValue({ success: true, result: [] })

    await getProjects()
    await getProject(7)
    await getProjectMembers(7)

    expect(request.mock.calls.map((call) => call[0])).toEqual(['/projects', '/projects/7', '/projects/7/members'])
  })

  it('searches candidates with the keyword url-encoded', async () => {
    request.mockResolvedValue({ success: true, result: [] })

    await getMemberCandidates(7, 'da n')

    expect(request).toHaveBeenCalledWith('/projects/7/member-candidates?keyword=da+n', { signal: undefined })
  })

  it('creates a project with name and description', async () => {
    request.mockResolvedValue({ success: true, result: { id: 9 } })

    await createProject({ name: 'Portal', description: null })

    expect(request).toHaveBeenCalledWith('/projects', { method: 'POST', body: { name: 'Portal', description: null } })
  })

  it('carries the project version on every membership write', async () => {
    request.mockResolvedValue({ success: true, result: {} })

    await addProjectMember(7, 3, 'Member', 'v1')
    await changeProjectMemberRole(7, 3, 'Manager', 'v2')
    await removeProjectMember(7, 3, 'v3')
    await updateProject(7, 'New', null, 'v4')

    expect(request).toHaveBeenNthCalledWith(1, '/projects/7/members', { method: 'POST', body: { userId: 3, role: 'Member', version: 'v1' } })
    expect(request).toHaveBeenNthCalledWith(2, '/projects/7/members/3/role', { method: 'PUT', body: { role: 'Manager', version: 'v2' } })
    expect(request).toHaveBeenNthCalledWith(3, '/projects/7/members/3?version=v3', { method: 'DELETE' })
    expect(request).toHaveBeenNthCalledWith(4, '/projects/7', { method: 'PUT', body: { name: 'New', description: null, version: 'v4' } })
  })
})

describe('project-scoped task and report routes (f12 §3)', () => {
  it('reads one project\'s board, task list, overdue list and creates in it', async () => {
    request.mockResolvedValue({ success: true, result: { columns: [] } })

    await getBoard(7, 'dueDate')
    await getTaskPage({ projectId: 7, status: 'Todo', start: 1, length: 50 })
    await getOverdueTasks(7, 1, 50)
    await createTask(7, { title: 'T', description: null })

    const paths = request.mock.calls.map((call) => call[0] as string)
    expect(paths[0]).toBe('/projects/7/tasks/board?sort=dueDate')
    expect(paths[1]).toMatch(/^\/projects\/7\/tasks\?/)
    expect(paths[2]).toBe('/projects/7/tasks?isOverdue=true&start=1&length=50')
    expect(paths[3]).toBe('/projects/7/tasks')
  })

  it('reads the cross-project aggregate (My tasks) from GET tasks, filtered by assignee', async () => {
    request.mockResolvedValue({ success: true, result: [] })

    await getTaskPage({ status: 'InProgress', assigneeId: 5, start: 1, length: 50 })

    const path = request.mock.calls[0][0] as string
    expect(path.startsWith('/tasks?')).toBe(true)
    expect(path).toContain('assigneeId=5')
    expect(path).toContain('status=InProgress')
  })

  it('reads reports under the project', async () => {
    request.mockResolvedValue({ success: true, result: {} })

    await getScorecard({ projectId: 7, from: '2026-01-01', to: '2026-01-31', granularity: 'Week' })

    expect(request.mock.calls[0][0]).toMatch(/^\/projects\/7\/reports\/scorecard\?/)
  })
})
