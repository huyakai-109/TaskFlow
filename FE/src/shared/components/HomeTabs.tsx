import clsx from 'clsx'
import type { ReactNode } from 'react'
import { NavLink } from 'react-router-dom'

const tabClass = ({ isActive }: { isActive: boolean }) =>
  clsx(
    '-mb-px border-b-2 px-[2px] py-[var(--space-2)] text-[length:var(--font-size-base)] no-underline max-[600px]:flex max-[600px]:min-h-11 max-[600px]:items-center',
    isActive ? 'border-accent font-semibold text-text' : 'border-transparent text-text-muted hover:text-text',
  )

/**
 * The Home level's header (f12 approved shell mock
 * `docs/design/mocks/f12-projects-shell-mock.html`, sections 3 and 4): the page
 * title "TaskFlow" and two tabs, Projects and My tasks. The tabs are real links
 * to `/projects` and `/my-tasks`, so each tab is a URL of its own (back button,
 * reload, a link to share), not client-only state. `actions` sits on the title
 * row (the Create project button).
 */
export function HomeTabs({ actions }: { actions?: ReactNode }) {
  return (
    <header className="flex flex-col gap-[var(--space-3)]">
      <div className="flex items-center justify-between gap-[var(--space-3)]">
        <h1 className="m-0 text-[length:var(--font-size-display)] font-semibold">TaskFlow</h1>
        {actions}
      </div>
      <nav aria-label="Home" className="flex gap-[18px] border-b border-border">
        <NavLink to="/projects" end className={tabClass}>
          Projects
        </NavLink>
        <NavLink to="/my-tasks" className={tabClass}>
          My tasks
        </NavLink>
      </nav>
    </header>
  )
}
