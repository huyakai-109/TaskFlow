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
  /**
   * True when no project is in the URL and this one is the *sticky* project: the
   * last one used on this device (f12 approved shell mock v6, "the current
   * project is sticky"). It keeps the sidebar's project block and the top bar's
   * Search and New task alive on Home and Profile; the breadcrumb does not show
   * it, because the page is not inside a project.
   */
  sticky?: boolean
}

export const ProjectContext = createContext<ProjectContextValue | null>(null)
