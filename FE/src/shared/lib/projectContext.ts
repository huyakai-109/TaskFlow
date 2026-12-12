import { createContext } from 'react'

import type { Project } from '../../api/types'

/**
 * The current project, provided by `app/ProjectRoute` for every screen under
 * `/projects/:projectId/...` (and by `app/TaskProjectScope` for task detail,
 * whose URL carries only the task id). `project.myPermissions` is what gates
 * actions inside a project (f12 §5 "Client permission gating"); the token's
 * permission strings only gate system actions (`ManageUsers`, `CreateProjects`).
 */
export interface ProjectContextValue {
  projectId: number
  project: Project
}

export const ProjectContext = createContext<ProjectContextValue | null>(null)
