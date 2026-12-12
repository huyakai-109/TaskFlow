import clsx from 'clsx'
import type { RefObject } from 'react'
import { Fragment } from 'react'
import { Link, useLocation, useMatch, useParams } from 'react-router-dom'

import { useTaskQuery } from '../features/task-detail/hooks/useTaskQuery'
import { NotificationBell } from '../features/notifications/components/NotificationBell'
import { AppLogo } from '../shared/components/AppLogo'
import { useAuthSession } from '../shared/hooks/useAuthSession'
import { useCurrentProject } from '../shared/hooks/useCurrentProject'
import { useIsAdmin } from '../shared/hooks/useIsAdmin'
import { useUsersQuery } from '../shared/hooks/useUsersQuery'
import { userLabel } from '../shared/lib/userLabel'

import { AvatarMenu } from './AvatarMenu'
import { pageSegments } from './pageSegments'
import { ProjectSwitcher } from './ProjectSwitcher'
import { TopbarSearch } from './TopbarSearch'
import { TopbarTaskTools } from './TopbarTaskTools'

function MenuIcon() {
  return (
    <svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round">
      <path d="M3 6h18M3 12h18M3 18h18" />
    </svg>
  )
}

function SidebarIcon() {
  return (
    <svg aria-hidden="true" width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <rect x="1.5" y="2.5" width="13" height="11" rx="1.5" />
      <path d="M6 2.5v11" />
    </svg>
  )
}

function Separator() {
  return (
    <span aria-hidden="true" className="text-text-muted opacity-50">
      /
    </span>
  )
}

interface TopbarProps {
  onOpenMobileMenu: () => void
  mobileMenuButtonRef: RefObject<HTMLButtonElement | null>
  /** Desktop sidebar toggle (the far-left button): collapses to the icon rail and back; the choice is remembered. */
  collapsed: boolean
  onToggleCollapse: () => void
  /** The URL names a project that is not loaded yet (so the crumb holds its place instead of jumping in). */
  projectPending: boolean
}

/**
 * One top bar for every page, full width above the sidebar and the page (f12
 * approved shell mock `docs/design/mocks/f12-projects-shell-mock.html`
 * v6, section 1; modelled on Azure DevOps and Jira):
 *
 * - left: the TaskFlow mark and name (a link to the Home level), then the
 *   breadcrumb `/ [Project ⌄] / Page`. The project crumb is the project
 *   switcher; the project name appears nowhere else on screen.
 * - far left: the sidebar toggle (desktop: collapse to the icon rail and back;
 *   390px: the menu button that opens the drawer).
 * - right: Search (Ctrl/Cmd+K, tasks of the current project, pages and projects; hidden at 440px and below) for every non-Admin, and New task (`C`) whenever there is a project to act
 *   on (the URL's, or the sticky last-used one), the bell, and the avatar
 *   menu (Profile, Theme, Log out); the theme lives only in that menu. There is no My tasks link here; it is
 *   in the sidebar, under the project block (shell mock v6).
 * - Admin: toggle, mark and name, and the avatar only.
 * - 390px: menu button, the mark, a compact project crumb; search moves into
 *   the menus.
 */
export function Topbar({ onOpenMobileMenu, mobileMenuButtonRef, collapsed, onToggleCollapse, projectPending }: TopbarProps) {
  const location = useLocation()
  const { userId: reportMemberId } = useParams<{ userId: string }>()
  const { userId: ownUserId } = useAuthSession()
  const isAdmin = useIsAdmin()
  const current = useCurrentProject()
  const usersQuery = useUsersQuery({ enabled: !isAdmin })

  const reportMember =
    reportMemberId !== undefined ? (usersQuery.data?.find((user) => user.id === Number(reportMemberId)) ?? null) : null
  const reportMemberName =
    reportMemberId !== undefined && Number(reportMemberId) === ownUserId ? 'Me' : (reportMember === null ? null : userLabel(reportMember))

  // Admin (shell mock section 7): mark and name only, the page carries its own title.
  const taskMatch = useMatch('/tasks/:id')
  // The `Board / #id title` crumb needs room; below 1024px the top bar is full, and the task page offers a Back to board link instead.
  const onTaskPage = taskMatch !== null && !isAdmin
  const taskQuery = useTaskQuery(isAdmin || taskMatch === null ? Number.NaN : Number(taskMatch.params.id))
  const pageParts: Array<string | { label: string; to: string }> = isAdmin ? [] : pageSegments(location.pathname, reportMemberName)
  if (taskMatch !== null && !isAdmin && pageParts.length === 1 && typeof pageParts[0] === 'string') {
    // `Project / Board / #12 title`: the Board crumb goes back to the project's board, the task is the current page.
    const taskLabel = taskQuery.data?.title === undefined ? pageParts[0] : `${pageParts[0]} ${taskQuery.data.title}`
    pageParts.splice(0, 1, ...(current === null ? [taskLabel] : [{ label: 'Board', to: `/projects/${current.projectId}/board` }, taskLabel]))
  }
  const segments = pageParts
  // The crumb names the project only on a project page; on Home and Profile the sticky project lives in the sidebar.
  const inProject = !isAdmin && ((current !== null && current.sticky !== true) || projectPending)

  return (
    <header className="flex min-h-[52px] shrink-0 items-center gap-[var(--space-3)] border-b border-border bg-surface px-[var(--space-4)] py-[var(--space-2)] max-[600px]:gap-[var(--space-2)] max-[600px]:px-[var(--space-3)]">
      <button
        type="button"
        aria-label={collapsed ? 'Expand sidebar' : 'Collapse sidebar'}
        aria-expanded={!collapsed}
        aria-controls="app-sidebar"
        className="inline-flex size-[30px] shrink-0 cursor-pointer items-center justify-center rounded-lg border border-border bg-surface-raised text-text-muted hover:bg-column hover:text-text max-[600px]:hidden"
        onClick={onToggleCollapse}
      >
        <SidebarIcon />
      </button>
      <button
        type="button"
        ref={mobileMenuButtonRef}
        aria-label="Open menu"
        className="inline-flex size-10 shrink-0 cursor-pointer items-center justify-center rounded-control border border-border bg-surface text-text min-[601px]:hidden"
        onClick={onOpenMobileMenu}
      >
        <MenuIcon />
      </button>

      <Link
        to={isAdmin ? '/accounts' : '/projects'}
        aria-label="TaskFlow home"
        className="flex shrink-0 items-center gap-[var(--space-2)] text-text no-underline"
      >
        <AppLogo />
        <span className="text-[length:var(--font-size-md)] font-bold max-[600px]:hidden">TaskFlow</span>
      </Link>

      <nav aria-label="Breadcrumb" className="min-w-0">
        <ol className="m-0 flex min-w-0 list-none items-center gap-[var(--space-2)] p-0 text-[length:var(--font-size-md)] text-text-muted">
          {inProject && (
            <li className="flex min-w-0 items-center gap-[var(--space-2)]">
              <span className="max-[600px]:hidden">
                <Separator />
              </span>
              {current !== null ? (
                <ProjectSwitcher />
              ) : (
                <span role="status" className="px-[8px] text-text-muted">
                  …
                </span>
              )}
            </li>
          )}
          {segments.map((segment, index) => {
            const last = index === segments.length - 1

            return (
              <Fragment key={index}>
                <li aria-hidden="true" className={clsx(inProject && 'max-[600px]:hidden', onTaskPage && 'max-[1023px]:hidden')}>
                  <Separator />
                </li>
                <li
                  aria-current={last ? 'page' : undefined}
                  className={clsx('truncate', last && 'font-semibold text-text', inProject && 'max-[600px]:hidden', onTaskPage && 'max-[1023px]:hidden')}
                >
                  {typeof segment === 'string' ? segment : <Link to={segment.to} className="text-text-muted no-underline hover:text-text hover:underline">{segment.label}</Link>}
                </li>
              </Fragment>
            )
          })}
        </ol>
      </nav>

      <div className="ml-auto flex shrink-0 items-center gap-[var(--space-3)] max-[600px]:gap-[var(--space-1)]">
        {!isAdmin && (
          <div className="max-[440px]:hidden">
            <TopbarSearch />
          </div>
        )}
        {!isAdmin && current !== null && <TopbarTaskTools />}
        {!isAdmin && <NotificationBell />}
        <AvatarMenu />
      </div>
    </header>
  )
}
