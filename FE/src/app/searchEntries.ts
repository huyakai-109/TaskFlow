export interface PageEntry {
  key: string
  label: string
  to: string
  /** The project the page belongs to, shown as a muted suffix; null for My tasks and All projects. */
  projectName: string | null
}

interface PageEntryOptions {
  project: { id: number; name: string; canManage: boolean } | null
}

/**
 * The pages the topbar search can jump to (f12 approved shell mock, section
 * 12): the current project's navigation as the sidebar shows it for this
 * caller (Members and Project settings only for a Manager), then My tasks and
 * All projects. With no current project only those two remain.
 */
export function buildPageEntries({ project }: PageEntryOptions): PageEntry[] {
  const entries: PageEntry[] = []

  if (project !== null) {
    const base = `/projects/${project.id}`
    const own = (key: string, label: string, path: string) => entries.push({ key, label, to: `${base}${path}`, projectName: project.name })

    own('board', 'Board', '/board')
    own('overdue', 'Overdue', '/overdue')
    own('team-capacity', 'Team capacity', '/team-capacity')
    own('reports', 'Reports', '/reports')

    if (project.canManage) {
      own('members', 'Members', '/settings/members')
      own('settings', 'Project settings', '/settings')
    }
  }

  entries.push({ key: 'my-tasks', label: 'My tasks', to: '/my-tasks', projectName: null })
  entries.push({ key: 'all-projects', label: 'All projects', to: '/projects', projectName: null })

  return entries
}

/** Case-insensitive "contains" on a label; a blank query matches nothing. */
export function matchesQuery(text: string, query: string): boolean {
  const q = query.trim().toLowerCase()
  return q.length > 0 && text.toLowerCase().includes(q)
}

export interface TextPart {
  text: string
  bold: boolean
}

/** Splits `text` around the first case-insensitive occurrence of `query` so the match can be bold. */
export function splitMatch(text: string, query: string): TextPart[] {
  const q = query.trim().toLowerCase()
  const at = q.length === 0 ? -1 : text.toLowerCase().indexOf(q)

  if (at < 0) {
    return [{ text, bold: false }]
  }

  return [
    { text: text.slice(0, at), bold: false },
    { text: text.slice(at, at + q.length), bold: true },
    { text: text.slice(at + q.length), bold: false },
  ].filter((part) => part.text.length > 0)
}
