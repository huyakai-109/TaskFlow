import clsx from 'clsx'
import { useRef } from 'react'
import type { ReactNode, RefObject } from 'react'
import { NavLink } from 'react-router-dom'

import { ThemeToggle } from '../shared/components/ThemeToggle'
import { useCurrentProject, useProjectPermission } from '../shared/hooks/useCurrentProject'
import { useDialogA11y } from '../shared/hooks/useDialogA11y'
import { useIsAdmin } from '../shared/hooks/useIsAdmin'
import { useOverdueTasksQuery } from '../shared/hooks/useOverdueTasksQuery'

function BoardIcon() {
  return (
    <svg aria-hidden="true" width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <rect x="1.5" y="2.5" width="13" height="11" rx="1.5" />
      <path d="M6 2.5v11M10.5 2.5v11" />
    </svg>
  )
}

function MembersIcon() {
  return (
    <svg aria-hidden="true" width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <circle cx="8" cy="5" r="2.5" />
      <path d="M2.5 14c0-3.3 2.5-5 5.5-5s5.5 1.7 5.5 5" />
    </svg>
  )
}

function MyTasksIcon() {
  return (
    <svg aria-hidden="true" width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <rect x="2" y="2" width="12" height="12" rx="2.5" />
      <path d="m5.2 8.2 2 2 3.6-4" />
    </svg>
  )
}

function ReportsIcon() {
  return (
    <svg aria-hidden="true" width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <path d="M2 2v11a1 1 0 0 0 1 1h11" />
      <path d="M4.5 11V7M8 11V4.5M11.5 11v-5" />
    </svg>
  )
}

function TeamCapacityIcon() {
  return (
    <svg aria-hidden="true" width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <circle cx="5.5" cy="5" r="2" />
      <circle cx="11" cy="6" r="1.6" />
      <path d="M1.5 13c0-2.5 1.8-3.8 4-3.8s4 1.3 4 3.8M9.8 9.6c1.7.1 3.2 1.3 3.2 3.4" />
    </svg>
  )
}

function AccountsIcon() {
  return (
    <svg aria-hidden="true" width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <circle cx="6" cy="5" r="2" />
      <path d="M1.5 13.5c0-2.5 1.8-4 4.5-4s4.5 1.5 4.5 4" />
      <path d="M11 3.5v3M9.5 5h3" />
    </svg>
  )
}

function CollapseIcon({ collapsed }: { collapsed: boolean }) {
  return (
    <svg
      aria-hidden="true"
      width="14"
      height="14"
      viewBox="0 0 16 16"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.6"
      strokeLinecap="round"
      strokeLinejoin="round"
      className={clsx('transition-transform duration-200 motion-reduce:transition-none', collapsed && 'rotate-180')}
    >
      <rect x="1.5" y="2.5" width="13" height="11" rx="1.5" />
      <path d="M6 2.5v11" />
      <path d="M10 6.5 8.5 8l1.5 1.5" />
    </svg>
  )
}

function CloseIcon() {
  return (
    <svg aria-hidden="true" width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round">
      <path d="m3 3 10 10M13 3 3 13" />
    </svg>
  )
}

const navLinkBaseClass = 'group relative flex min-h-[34px] items-center gap-[var(--space-2)] rounded-control px-[var(--space-2)] text-[length:var(--font-size-base)] no-underline'

function navLinkClass(collapsed: boolean) {
  return ({ isActive }: { isActive: boolean }) =>
    clsx(
      navLinkBaseClass,
      collapsed && 'justify-center px-0',
      isActive ? 'bg-accent-soft font-medium text-accent-ink' : 'text-text-muted hover:bg-column hover:text-text',
    )
}

/** Shown next to the icon when expanded; collapsed into a small dot badge when collapsed (item 3 of the layout fix). */
function Counter({ count, collapsed }: { count: number; collapsed: boolean }) {
  if (count <= 0) {
    return null
  }

  if (collapsed) {
    return (
      <span
        aria-hidden="true"
        className="absolute top-0.5 right-0.5 size-[7px] rounded-pill bg-danger"
      />
    )
  }

  return <span className="ml-auto text-text-muted">{count}</span>
}

/** Visible only when the sidebar is collapsed, on hover/focus of the nav item — plain CSS tooltip, no new dependency. */
function CollapsedTooltip({ children }: { children: ReactNode }) {
  return (
    <span
      role="tooltip"
      className="pointer-events-none absolute left-[calc(100%+8px)] top-1/2 z-20 -translate-y-1/2 whitespace-nowrap rounded-control border border-border bg-surface-raised px-[var(--space-2)] py-[var(--space-1)] text-[length:var(--font-size-xs)] text-text opacity-0 shadow-raised group-hover:opacity-100 group-focus-visible:opacity-100"
    >
      {children}
    </span>
  )
}

interface NavProps {
  collapsed: boolean
  onNavigate?: () => void
}

/** Overdue + its count. Its own component so the overdue query only runs when it is mounted, i.e. inside a project. */
function OverdueNavLink({ projectId, collapsed, onNavigate }: NavProps & { projectId: number }) {
  const overdueTasksQuery = useOverdueTasksQuery()
  const overdueCount = overdueTasksQuery.data?.pages.at(-1)?.pagination?.totalItems ?? 0

  return (
    <NavLink to={`/projects/${projectId}/overdue`} className={navLinkClass(collapsed)} onClick={onNavigate}>
      <span className="size-2 shrink-0 rounded-pill bg-danger" aria-hidden="true" />
      {!collapsed && 'Overdue'}
      <Counter count={overdueCount} collapsed={collapsed} />
      {collapsed && <CollapsedTooltip>Overdue{overdueCount > 0 && ` (${overdueCount})`}</CollapsedTooltip>}
    </NavLink>
  )
}

function ProjectsIcon() {
  return (
    <svg aria-hidden="true" width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <rect x="2" y="2.5" width="12" height="3" rx="1" />
      <rect x="2" y="7" width="12" height="3" rx="1" />
      <rect x="2" y="11.5" width="12" height="2.5" rx="1" />
    </svg>
  )
}

function SettingsIcon() {
  return (
    <svg aria-hidden="true" width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <circle cx="8" cy="8" r="2" />
      <path d="M8 1.5v2M8 12.5v2M1.5 8h2M12.5 8h2M3.4 3.4l1.4 1.4M11.2 11.2l1.4 1.4M3.4 12.6l1.4-1.4M11.2 4.8l1.4-1.4" />
    </svg>
  )
}

/** The project's tile, name and my role, the head of the project block (shell mock `sbhead`). Not a switcher: switching is the top bar's project crumb. */
function ProjectHead({ collapsed }: { collapsed: boolean }) {
  const current = useCurrentProject()

  if (current === null) {
    return null
  }

  const { name, myRole } = current.project

  // Collapsed rail (shell mock v6, section 5): no tile, the icons start straight away.
  if (collapsed) {
    return null
  }

  return (
    <div className="flex items-center gap-[10px] px-[var(--space-2)] pb-[var(--space-2)]">
      <span
        aria-hidden="true"
        className="flex size-8 shrink-0 items-center justify-center rounded-lg bg-accent text-[length:var(--font-size-md)] font-bold text-on-accent"
      >
        {name.trim().charAt(0).toUpperCase() || '?'}
      </span>
      <span className="flex min-w-0 flex-col">
        <span className="truncate font-semibold">{name}</span>
        <span className="text-[length:var(--font-size-xs)] leading-4 text-text-muted">{myRole}</span>
      </span>
    </div>
  )
}

/**
 * The project's own navigation (f12 approved shell mock, section 1): Board,
 * Overdue (with its count), Team capacity, Reports, Members. Reports is visible
 * to every project role: `ViewReports` only changes what `reports` redirects to
 * and whether the scope picker/Export show (`docs/design/SPEC.md` section 11.1,
 * ADR 0008). Members goes to the read-only list for a Member and to the
 * Members tab for a Manager; "Project settings" is the Manager's, pinned at the
 * bottom (`ProjectSettingsLink`).
 */
function ProjectNav({ collapsed, onNavigate }: NavProps) {
  const current = useCurrentProject()

  if (current === null) {
    return null
  }

  const { projectId } = current

  return (
    <nav aria-label="Project" className="flex flex-col gap-[2px]">
      <NavLink to={`/projects/${projectId}/board`} className={navLinkClass(collapsed)} onClick={onNavigate}>
        <BoardIcon />
        {!collapsed && 'Board'}
        {collapsed && <CollapsedTooltip>Board</CollapsedTooltip>}
      </NavLink>
      <OverdueNavLink projectId={projectId} collapsed={collapsed} onNavigate={onNavigate} />
      <NavLink to={`/projects/${projectId}/team-capacity`} className={navLinkClass(collapsed)} onClick={onNavigate}>
        <TeamCapacityIcon />
        {!collapsed && 'Team capacity'}
        {collapsed && <CollapsedTooltip>Team capacity</CollapsedTooltip>}
      </NavLink>
      <NavLink to={`/projects/${projectId}/reports`} className={navLinkClass(collapsed)} onClick={onNavigate}>
        <ReportsIcon />
        {!collapsed && 'Reports'}
        {collapsed && <CollapsedTooltip>Reports</CollapsedTooltip>}
      </NavLink>
      <NavLink to={`/projects/${projectId}/settings/members`} className={navLinkClass(collapsed)} onClick={onNavigate}>
        <MembersIcon />
        {!collapsed && 'Members'}
        {collapsed && <CollapsedTooltip>Members</CollapsedTooltip>}
      </NavLink>
    </nav>
  )
}

/** "Project settings" for a project Manager (General and Members tabs). */
function ProjectSettingsLink({ collapsed, onNavigate }: NavProps) {
  const current = useCurrentProject()
  const canManage = useProjectPermission('ManageProjectMembers')

  if (current === null || !canManage) {
    return null
  }

  return (
    <NavLink to={`/projects/${current.projectId}/settings`} end className={navLinkClass(collapsed)} onClick={onNavigate}>
      <SettingsIcon />
      {!collapsed && 'Project settings'}
      {collapsed && <CollapsedTooltip>Project settings</CollapsedTooltip>}
    </NavLink>
  )
}

function AccountsLink({ collapsed, onNavigate }: NavProps) {
  return (
    <NavLink to="/accounts" className={navLinkClass(collapsed)} onClick={onNavigate}>
      <AccountsIcon />
      {!collapsed && 'Accounts'}
      {collapsed && <CollapsedTooltip>Accounts</CollapsedTooltip>}
    </NavLink>
  )
}

/**
 * Everything the sidebar and the drawer show, from one place so they cannot
 * drift (f12 approved shell mock v6, sections 1 to 8). The sidebar is always
 * there: the sticky project's block (tile, name, role, Board, Overdue, Team
 * capacity, Reports, Members), a hairline, then the two cross-project pages,
 * My tasks and All projects, with no heading. A user with no project sees
 * only those two. The Admin sees Accounts only.
 */
function SidebarContent({ collapsed, onNavigate }: NavProps) {
  const isAdmin = useIsAdmin()
  const current = useCurrentProject()

  if (isAdmin) {
    return (
      <nav aria-label="Primary" className="flex flex-col gap-[2px]">
        <AccountsLink collapsed={collapsed} onNavigate={onNavigate} />
      </nav>
    )
  }

  return (
    <>
      <ProjectHead collapsed={collapsed} />
      <ProjectNav collapsed={collapsed} onNavigate={onNavigate} />
      {current !== null && <div role="separator" className="mx-[var(--space-2)] my-[var(--space-1)] h-px bg-border" />}
      <nav aria-label="Everywhere" className="flex flex-col gap-[2px]">
        <NavLink to="/my-tasks" className={navLinkClass(collapsed)} onClick={onNavigate}>
          <MyTasksIcon />
          {!collapsed && 'My tasks'}
          {collapsed && <CollapsedTooltip>My tasks</CollapsedTooltip>}
        </NavLink>
        <NavLink to="/projects" end className={navLinkClass(collapsed)} onClick={onNavigate}>
          <ProjectsIcon />
          {!collapsed && 'All projects'}
          {collapsed && <CollapsedTooltip>All projects</CollapsedTooltip>}
        </NavLink>
      </nav>
    </>
  )
}

interface MobileSidebarDrawerProps {
  onClose: () => void
  triggerRef: RefObject<HTMLButtonElement | null>
}

/**
 * The <600px drawer (`docs/design/SPEC.md` section 3; approved shell mock v6,
 * section 8): the same content as the sidebar. Mounted only while open, so it
 * is out of the tab order when closed; focus management is `useDialogA11y`, so
 * Esc closes only the topmost layer.
 */
function MobileSidebarDrawer({ onClose, triggerRef }: MobileSidebarDrawerProps) {
  const closeButtonRef = useRef<HTMLButtonElement>(null)
  useDialogA11y(closeButtonRef, onClose)

  function closeAndReturnFocus() {
    onClose()
    triggerRef.current?.focus()
  }

  return (
    <div className="fixed inset-0 z-50 min-[601px]:hidden">
      <div aria-hidden="true" className="absolute inset-0 bg-overlay" onClick={closeAndReturnFocus} />
      <aside
        role="dialog"
        aria-modal="true"
        aria-label="Primary navigation"
        className="relative flex h-full w-[300px] max-w-[85vw] flex-col gap-[var(--space-2)] overflow-y-auto border-r border-border bg-sidebar p-[var(--space-4)]"
      >
        <div className="mb-[var(--space-2)] flex items-center gap-[var(--space-2)]">
          <button
            type="button"
            ref={closeButtonRef}
            aria-label="Close menu"
            className="inline-flex size-10 cursor-pointer items-center justify-center rounded-control border-0 bg-transparent text-text-muted hover:bg-column"
            onClick={closeAndReturnFocus}
          >
            <CloseIcon />
          </button>
          <span className="text-[length:var(--font-size-md)] font-bold">TaskFlow</span>
        </div>

        <SidebarContent collapsed={false} onNavigate={closeAndReturnFocus} />
        <ProjectSettingsLink collapsed={false} onNavigate={closeAndReturnFocus} />

        <div className="mt-auto flex items-center gap-[var(--space-2)] border-t border-border pt-[var(--space-3)] text-[length:var(--font-size-base)] text-text-muted">
          <ThemeToggle />
          Theme
        </div>
      </aside>
    </div>
  )
}

interface SidebarProps {
  collapsed: boolean
  onToggleCollapse: () => void
  mobileOpen: boolean
  onCloseMobile: () => void
  mobileTriggerRef: RefObject<HTMLButtonElement | null>
}

/**
 * The sidebar (f12 approved shell mock
 * `docs/design/mocks/f12-projects-shell-mock.html` v6, sections 1, 5 and 7):
 * always present on every page. No brand, no switcher, no profile block (the
 * top bar has the brand, the project crumb and the avatar menu). The current
 * project's block, a hairline, My tasks and All projects, then at the bottom
 * "Project settings" (Manager) and the collapse arrow. The current project is
 * sticky: the one in the URL, else the last one used (`useProjectScope`).
 * Collapsed (60px): icons only, a hairline between the two groups. Admin:
 * Accounts only.
 *
 * Desktop (>=601px): a collapsible rail (216px, 60px collapsed,
 * `useSidebarCollapse`, persisted, also toggled by the top bar's far-left
 * button). Below 601px: hidden in favour of `MobileSidebarDrawer`, opened from
 * the top bar's menu button.
 */
export function Sidebar({ collapsed, onToggleCollapse, mobileOpen, onCloseMobile, mobileTriggerRef }: SidebarProps) {
  const isAdmin = useIsAdmin()

  return (
    <>
      <aside
        id="app-sidebar"
        className={clsx(
          'hidden h-full shrink-0 flex-col gap-[var(--space-2)] overflow-y-auto border-r border-border bg-sidebar p-[var(--space-3)] transition-[width] duration-200 motion-reduce:transition-none min-[601px]:flex',
          collapsed ? 'w-[60px]' : 'w-[216px]',
        )}
      >
        <SidebarContent collapsed={collapsed} />

        <div className={clsx('mt-auto flex gap-[2px] border-t border-border pt-[var(--space-2)]', collapsed ? 'flex-col items-stretch' : 'items-center')}>
          {!isAdmin && (
            <div className={clsx(!collapsed && 'min-w-0 flex-1')}>
              <ProjectSettingsLink collapsed={collapsed} />
            </div>
          )}
          <button
            type="button"
            aria-expanded={!collapsed}
            aria-label={collapsed ? 'Expand sidebar' : 'Collapse sidebar'}
            className={clsx(
              'inline-flex size-8 shrink-0 cursor-pointer items-center justify-center self-center rounded-control border-0 bg-transparent text-text-muted hover:bg-column hover:text-text',
              !collapsed && 'ml-auto',
            )}
            onClick={onToggleCollapse}
          >
            <CollapseIcon collapsed={collapsed} />
          </button>
        </div>
      </aside>

      {mobileOpen && <MobileSidebarDrawer onClose={onCloseMobile} triggerRef={mobileTriggerRef} />}
    </>
  )
}
