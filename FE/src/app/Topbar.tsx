import type { RefObject } from 'react'
import { Link, useLocation, useParams } from 'react-router-dom'

import { NotificationBell } from '../features/notifications/components/NotificationBell'
import { ThemeToggle } from '../shared/components/ThemeToggle'
import { useAuthSession } from '../shared/hooks/useAuthSession'
import { useHasPermission } from '../shared/hooks/useHasPermission'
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

interface Crumb {
  parent: string | null
  current: string
}

/** `docs/design/SPEC.md` §3: "parent / current", parent muted 15/400, current 15/600. Task detail uses its own back-link form instead (handled separately below). */
function crumbFor(pathname: string): Crumb {
  if (pathname === '/board') return { parent: null, current: 'Board' }
  if (pathname === '/my-tasks') return { parent: null, current: 'My tasks' }
  if (pathname === '/team-capacity') return { parent: null, current: 'Team capacity' }
  if (pathname === '/profile') return { parent: null, current: 'Profile' }
  if (pathname === '/accounts') return { parent: null, current: 'Accounts' }
  if (pathname === '/overdue') return { parent: 'Views', current: 'Overdue' }
  return { parent: null, current: 'TaskFlow' }
}

/** §11.1 — "Reports / Team", "Reports / Me", "Reports / {displayName}". */
function reportsCrumb(pathname: string, memberName: string | null): Crumb | null {
  if (pathname === '/reports/team') return { parent: 'Reports', current: 'Team' }
  if (pathname === '/reports/me') return { parent: 'Reports', current: 'Me' }
  if (pathname.startsWith('/reports/members/')) return { parent: 'Reports', current: memberName ?? '…' }
  return null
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
  // f12: a session without `ViewTasks` (the Admin) gets no search, New task or
  // bell, and the task-side roster (a 403 for it) is not requested.
  const canViewTasks = useHasPermission('ViewTasks')
  const usersQuery = useUsersQuery({ enabled: canViewTasks })

  const isTaskDetail = location.pathname.startsWith('/tasks/')
  const reportMember =
    reportMemberId !== undefined ? (usersQuery.data?.find((user) => user.id === Number(reportMemberId)) ?? null) : null
  const reportMemberName =
    reportMemberId !== undefined && Number(reportMemberId) === ownUserId ? 'Me' : (reportMember === null ? null : userLabel(reportMember))

  const crumb = reportsCrumb(location.pathname, reportMemberName) ?? crumbFor(location.pathname)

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
        <Link
          to="/board"
          className="text-[length:var(--font-size-md)] text-text-muted no-underline hover:underline"
        >
          ‹ Board / <span className="font-mono">#{params.id}</span>
        </Link>
      ) : (
        <p className="m-0 flex items-baseline gap-[var(--space-1)] text-[length:var(--font-size-md)]">
          {crumb.parent !== null && <span className="text-text-muted">{crumb.parent} /</span>}
          <span className="font-semibold text-text">{crumb.current}</span>
        </p>
      )}

      <div className="ml-auto flex items-center gap-[var(--space-3)] max-[600px]:gap-[var(--space-2)]">
        {canViewTasks && <TopbarTaskTools />}
        <ThemeToggle />
        {canViewTasks && <NotificationBell />}
      </div>
    </header>
  )
}
