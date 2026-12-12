import type { RefObject } from 'react'
import { Fragment } from 'react'
import { Link, useLocation, useParams } from 'react-router-dom'

import { NotificationBell } from '../features/notifications/components/NotificationBell'
import { ThemeToggle } from '../shared/components/ThemeToggle'
import { useAuthSession } from '../shared/hooks/useAuthSession'
import { useCurrentProject } from '../shared/hooks/useCurrentProject'
import { useIsAdmin } from '../shared/hooks/useIsAdmin'
import { useUsersQuery } from '../shared/hooks/useUsersQuery'
import { userLabel } from '../shared/lib/userLabel'

import { TopbarTaskTools } from './TopbarTaskTools'

function MenuIcon() {
  return (
    <svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round">
      <path d="M3 6h18M3 12h18M3 18h18" />
    </svg>
  )
}

/**
 * Breadcrumb segments, last one current (`docs/design/SPEC.md` §3, §14; approved
 * mock section 1: "Website Redesign › Board"). Project pages lead with the
 * project's name; cross-project pages have a single segment.
 */
function crumbFor(pathname: string, projectName: string | null, memberName: string | null): string[] {
  const project = projectName ?? '…'
  const projectMatch = /^\/projects\/[^/]+\/(.*)$/.exec(pathname)

  if (projectMatch !== null) {
    const rest = projectMatch[1].replace(/\/$/, '')
    if (rest === 'board') return [project, 'Board']
    if (rest === 'overdue') return [project, 'Overdue']
    if (rest === 'team-capacity') return [project, 'Team capacity']
    if (rest === 'reports/team') return [project, 'Reports', 'Team']
    if (rest === 'reports/me') return [project, 'Reports', 'Me']
    if (rest.startsWith('reports/members/')) return [project, 'Reports', memberName ?? '…']
    if (rest === 'settings') return [project, 'Settings']
    if (rest === 'settings/members') return [project, 'Members']
    return [project]
  }

  if (pathname === '/projects') return ['Projects']
  if (pathname === '/my-tasks') return ['My tasks']
  if (pathname === '/profile') return ['Profile']
  if (pathname === '/accounts') return ['Accounts']
  return ['TaskFlow']
}

interface TopbarProps {
  onOpenMobileMenu: () => void
  mobileMenuButtonRef: RefObject<HTMLButtonElement | null>
}

/**
 * `docs/design/SPEC.md` §3 — one topbar for every page, pinned above
 * `<main>` (layout fix; it used to be BoardPage's own toolbar, scoped to one
 * page). Breadcrumb on the left (back-link form on Task detail); search
 * (`⌘K`), New task (`C`), theme toggle and the notification bell on the
 * right, all working from any page now instead of only the Board.
 */
export function Topbar({ onOpenMobileMenu, mobileMenuButtonRef }: TopbarProps) {
  const location = useLocation()
  const params = useParams<{ id: string }>()
  const { userId: reportMemberId } = useParams<{ userId: string }>()
  const { userId: ownUserId } = useAuthSession()
  // f12: the Admin gets no search, New task or bell, and no project roster is requested.
  const isAdmin = useIsAdmin()
  const current = useCurrentProject()
  const usersQuery = useUsersQuery({ enabled: !isAdmin })

  const isTaskDetail = location.pathname.startsWith('/tasks/')
  const reportMember =
    reportMemberId !== undefined ? (usersQuery.data?.find((user) => user.id === Number(reportMemberId)) ?? null) : null
  const reportMemberName =
    reportMemberId !== undefined && Number(reportMemberId) === ownUserId ? 'Me' : (reportMember === null ? null : userLabel(reportMember))

  const projectName = current?.project.name ?? null
  const segments = crumbFor(location.pathname, projectName, reportMemberName)

  return (
    <header className="flex min-h-[57px] items-center gap-[var(--space-3)] border-b border-border bg-surface px-[var(--space-5)] py-[var(--space-2)] max-[600px]:px-[var(--space-4)]">
      <button
        type="button"
        ref={mobileMenuButtonRef}
        aria-label="Open menu"
        className="inline-flex size-9 shrink-0 cursor-pointer items-center justify-center rounded-control border border-border bg-surface text-text min-[601px]:hidden"
        onClick={onOpenMobileMenu}
      >
        <MenuIcon />
      </button>

      {isTaskDetail ? (
        <p className="m-0 flex min-w-0 items-baseline gap-[var(--space-1)] text-[length:var(--font-size-md)] text-text-muted">
          {current !== null ? (
            <Link to={`/projects/${current.projectId}/board`} className="truncate text-accent-ink no-underline hover:underline">
              {current.project.name}
            </Link>
          ) : (
            <span>…</span>
          )}
          <span aria-hidden="true">›</span>
          <span className="font-mono">#{params.id}</span>
        </p>
      ) : (
        <p className="m-0 flex min-w-0 items-baseline gap-[var(--space-1)] text-[length:var(--font-size-md)]">
          {segments.map((segment, index) => (
            <Fragment key={index}>
              {index > 0 && (
                <span aria-hidden="true" className="text-text-muted">
                  ›
                </span>
              )}
              <span className={index === segments.length - 1 ? 'truncate font-semibold text-text' : 'truncate text-text-muted'}>{segment}</span>
            </Fragment>
          ))}
        </p>
      )}

      <div className="ml-auto flex items-center gap-[var(--space-3)] max-[600px]:gap-[var(--space-2)]">
        {!isAdmin && current !== null && <TopbarTaskTools />}
        <ThemeToggle />
        {!isAdmin && <NotificationBell />}
      </div>
    </header>
  )
}
