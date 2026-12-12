import type { ReactNode } from 'react'

import type { Project } from '../api/types'
import { ProjectContext } from '../shared/lib/projectContext'

import { fakeProject } from './projectFixtures'

/** Test helper: renders `children` inside a project, with `ProjectContext` provided as `app/AppLayout` does. */
export function TestProject({ children, project }: { children: ReactNode; project?: Partial<Project> }) {
  const value = fakeProject(project)
  return <ProjectContext.Provider value={{ projectId: value.id, project: value }}>{children}</ProjectContext.Provider>
}
