import { useQuery } from '@tanstack/react-query'

import { getProjects } from '../../api/projects'

export const PROJECTS_QUERY_KEY = ['projects'] as const

/** `GET projects` — only my projects. Feeds the switcher, the Projects page, the chips' names and the roster of cross-project screens. */
export function useProjectsQuery(options: { enabled?: boolean } = {}) {
  return useQuery({
    queryKey: PROJECTS_QUERY_KEY,
    queryFn: ({ signal }) => getProjects(signal),
    enabled: options.enabled ?? true,
  })
}
