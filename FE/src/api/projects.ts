import { request } from './client'
import type {
  Project,
  ProjectListItem,
  ProjectMember,
  ProjectMemberCandidate,
  ProjectMemberRemoved,
  ProjectRole,
  ResultRes,
} from './types'

/**
 * `docs/features/f12-roles-and-projects.md` §3 "PR2 — projects and
 * membership". Every membership write carries the project's `version`
 * (`Projects.Version`, bumped by each membership change, R10): the caller
 * reads it from `GET projects/{id}` and refetches after every write.
 */

/** `GET projects` — only the caller's projects, ordered by name. */
export async function getProjects(signal?: AbortSignal): Promise<ProjectListItem[]> {
  const envelope = await request<ResultRes<ProjectListItem[]>>('/projects', { signal })
  return envelope.result ?? []
}

export interface CreateProjectInput {
  name: string
  description: string | null
}

/** `POST projects` — `CreateProjects` policy; the creator becomes the first Manager. */
export async function createProject(input: CreateProjectInput): Promise<Project> {
  const envelope = await request<ResultRes<Project>>('/projects', { method: 'POST', body: input })

  if (envelope.result == null) {
    throw new Error('POST /projects returned no result')
  }

  return envelope.result
}

/** `GET projects/{id}` — a non-member gets the same not-found response as a missing id (R14). */
export async function getProject(id: number, signal?: AbortSignal): Promise<Project> {
  const envelope = await request<ResultRes<Project>>(`/projects/${id}`, { signal })

  if (envelope.result == null) {
    throw new Error(`GET /projects/${id} returned no result`)
  }

  return envelope.result
}

export async function getProjectMembers(id: number, signal?: AbortSignal): Promise<ProjectMember[]> {
  const envelope = await request<ResultRes<ProjectMember[]>>(`/projects/${id}/members`, { signal })
  return envelope.result ?? []
}

/** `GET projects/{id}/member-candidates?keyword=` — Manager only, keyword 2..50, at most 20 results. */
export async function getMemberCandidates(id: number, keyword: string, signal?: AbortSignal): Promise<ProjectMemberCandidate[]> {
  const query = new URLSearchParams({ keyword })
  const envelope = await request<ResultRes<ProjectMemberCandidate[]>>(`/projects/${id}/member-candidates?${query.toString()}`, { signal })
  return envelope.result ?? []
}

export async function addProjectMember(id: number, userId: number, role: ProjectRole, version: string): Promise<ProjectMember> {
  const envelope = await request<ResultRes<ProjectMember>>(`/projects/${id}/members`, {
    method: 'POST',
    body: { userId, role, version },
  })

  if (envelope.result == null) {
    throw new Error(`POST /projects/${id}/members returned no result`)
  }

  return envelope.result
}

export async function changeProjectMemberRole(id: number, userId: number, role: ProjectRole, version: string): Promise<ProjectMember> {
  const envelope = await request<ResultRes<ProjectMember>>(`/projects/${id}/members/${userId}/role`, {
    method: 'PUT',
    body: { role, version },
  })

  if (envelope.result == null) {
    throw new Error(`PUT /projects/${id}/members/${userId}/role returned no result`)
  }

  return envelope.result
}

/** `DELETE projects/{id}/members/{userId}?version=` — a Manager, or the member themselves (leave). Runs the R11 removal cascade. */
export async function removeProjectMember(id: number, userId: number, version: string): Promise<ProjectMemberRemoved> {
  const query = new URLSearchParams({ version })
  const envelope = await request<ResultRes<ProjectMemberRemoved>>(`/projects/${id}/members/${userId}?${query.toString()}`, {
    method: 'DELETE',
  })

  if (envelope.result == null) {
    throw new Error(`DELETE /projects/${id}/members/${userId} returned no result`)
  }

  return envelope.result
}

/** `PUT projects/{id}` — project Manager only; rename and description (the only project edit in F12). */
export async function updateProject(id: number, name: string, description: string | null, version: string): Promise<Project> {
  const envelope = await request<ResultRes<Project>>(`/projects/${id}`, {
    method: 'PUT',
    body: { name, description, version },
  })

  if (envelope.result == null) {
    throw new Error(`PUT /projects/${id} returned no result`)
  }

  return envelope.result
}
