import clsx from 'clsx'
import { NavLink, Outlet } from 'react-router-dom'

import { useCurrentProject, useProjectPermission } from '../../shared/hooks/useCurrentProject'
import { useProjectMembersQuery } from '../../shared/hooks/useProjectMembersQuery'

import { LeaveProjectControl } from './components/LeaveProjectControl'

function tabClass({ isActive }: { isActive: boolean }) {
  return clsx(
    '-mb-px inline-flex min-h-10 items-center border-b-2 px-[var(--space-3)] text-[length:var(--font-size-base)] no-underline',
    isActive ? 'border-accent font-semibold text-text' : 'border-transparent text-text-muted hover:text-text',
  )
}

/**
 * Frame of `/projects/:projectId/settings` (f12 §11; approved mock section 4).
 * A project Manager sees "Project settings" with General and Members tabs; a
 * project Member sees only "Members" (read-only list). "Leave project" is for
 * everyone, for themselves.
 */
export function ProjectSettingsLayout() {
  const current = useCurrentProject()
  const canManage = useProjectPermission('ManageProjectMembers')
  const membersQuery = useProjectMembersQuery(current?.projectId ?? 0)

  if (current === null) {
    return null
  }

  const memberCount = membersQuery.data?.length ?? current.project.memberCount

  return (
    <section className="flex flex-col gap-[var(--space-4)]">
      <div className="flex flex-wrap items-center justify-between gap-[var(--space-3)]">
        <h1 className="m-0 text-[length:var(--font-size-display)] font-semibold">{canManage ? 'Project settings' : 'Members'}</h1>
        <LeaveProjectControl />
      </div>

      {canManage && (
        <nav aria-label="Project settings" className="flex gap-[var(--space-1)] border-b border-border">
          <NavLink to={`/projects/${current.projectId}/settings`} end className={tabClass}>
            General
          </NavLink>
          <NavLink to={`/projects/${current.projectId}/settings/members`} className={tabClass}>
            Members · {memberCount}
          </NavLink>
        </nav>
      )}

      <Outlet />
    </section>
  )
}
