/**
 * The page part of the breadcrumb and of the browser tab title, without the
 * project (f12 approved shell mock, section 1: `TaskFlow / Project A / Board`).
 * Pure so the top bar and the tab title cannot drift apart. `memberName` is the
 * report member's name once known.
 */
export function pageSegments(pathname: string, memberName: string | null = null): string[] {
  const projectMatch = /^\/projects\/[^/]+\/(.*)$/.exec(pathname)

  if (projectMatch !== null) {
    const rest = projectMatch[1].replace(/\/$/, '')
    if (rest === 'board') return ['Board']
    if (rest === 'overdue') return ['Overdue']
    if (rest === 'team-capacity') return ['Team capacity']
    if (rest === 'reports/team') return ['Reports', 'Team']
    if (rest === 'reports/me') return ['Reports', 'Me']
    if (rest.startsWith('reports/members/')) return ['Reports', memberName ?? '…']
    if (rest === 'settings') return ['Project settings']
    if (rest === 'settings/members') return ['Members']
    return []
  }

  const task = /^\/tasks\/([^/]+)$/.exec(pathname)
  if (task !== null) return [`#${task[1]}`]

  if (pathname === '/projects') return ['Projects']
  if (pathname === '/my-tasks') return ['My tasks']
  if (pathname === '/profile') return ['Profile']
  if (pathname === '/accounts') return ['Accounts']
  return []
}

/** `Page - Project - TaskFlow` inside a project, `Page - TaskFlow` elsewhere, plain `TaskFlow` with no page. */
export function documentTitle(pathname: string, projectName: string | null, memberName: string | null = null): string {
  const page = pageSegments(pathname, memberName)[0]
  const parts = [page, projectName !== null && projectName !== '' ? projectName : undefined, 'TaskFlow']
  return parts.filter((part): part is string => part !== undefined).join(' - ')
}
