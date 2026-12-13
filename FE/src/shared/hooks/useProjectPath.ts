import { useRequiredProjectId } from './useCurrentProject'

/** Builds a path inside the current project: `projectPath('/reports/me')` → `/projects/7/reports/me`. */
export function useProjectPath(): (subpath: string) => string {
  const projectId = useRequiredProjectId()
  return (subpath) => `/projects/${projectId}${subpath}`
}
