import clsx from 'clsx'
import { useId, useState } from 'react'
import { useNavigate } from 'react-router-dom'

import { CreateProjectDialog } from '../features/projects/components/CreateProjectDialog'
import { RoleChip } from '../shared/components/RoleChip'
import { useCurrentProject } from '../shared/hooks/useCurrentProject'
import { useHasPermission } from '../shared/hooks/useHasPermission'
import { useMenu } from '../shared/hooks/useMenu'
import { useProjectsQuery } from '../shared/hooks/useProjectsQuery'

function Caret({ open }: { open: boolean }) {
  return (
    <svg aria-hidden="true" width="14" height="14" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round" className={clsx('shrink-0 text-text-muted', open && 'rotate-180')}>
      <path d="m4 6 4 4 4-4" />
    </svg>
  )
}

function ProjectGlyph({ letter, active, size }: { letter: string; active: boolean; size: 18 | 22 }) {
  return (
    <span
      aria-hidden="true"
      className={clsx(
        'flex shrink-0 items-center justify-center font-bold',
        active ? 'bg-accent text-on-accent' : 'border border-border bg-surface-raised text-text',
        size === 18 ? 'size-[18px] rounded-[5px] text-[11px]' : 'size-[22px] rounded-md text-[length:var(--font-size-xs)]',
      )}
    >
      {letter}
    </span>
  )
}

function firstLetter(name: string): string {
  return name.trim().charAt(0).toUpperCase() || '?'
}

/**
 * The project switcher, which is the project crumb of the top bar's
 * breadcrumb (f12 approved shell mock `docs/design/mocks/f12-projects-shell-mock.html`,
 * sections 1, 2 and 8): `TaskFlow / [Project A ⌄] / Board`. Closed it shows
 * the current project; open it lists only my projects with their role chips,
 * "All projects", and "New project" only with the system `CreateProjects`
 * permission. It only renders inside a project.
 *
 * Keyboard: Enter or Space (the button's own click) opens it and focuses the
 * current project; ArrowUp/ArrowDown/Home/End move; Enter picks; Escape closes
 * and returns focus to the button; Tab closes (`useMenu`). Items are
 * `menuitem`s inside a `menu`. The last used project is kept by
 * `useProjectScope`, so the highlighted item is the one you are in.
 */
export function ProjectSwitcher() {
  const navigate = useNavigate()
  const current = useCurrentProject()
  const projectsQuery = useProjectsQuery()
  const canCreate = useHasPermission('CreateProjects')
  const [createOpen, setCreateOpen] = useState(false)
  const projects = projectsQuery.data ?? []
  const { open, setOpen, rootRef, buttonRef, close, onMenuKeyDown } = useMenu(projects.length)
  const menuId = useId()

  function go(path: string) {
    close(false)
    navigate(path)
  }

  const name = current?.project.name ?? ''

  return (
    <div ref={rootRef} className="relative min-w-0">
      <button
        type="button"
        ref={buttonRef}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? menuId : undefined}
        aria-label={`Project: ${name}`}
        className={clsx(
          'flex min-h-8 max-w-full cursor-pointer items-center gap-[6px] rounded-lg border bg-surface-raised px-[8px] py-[3px] text-[length:var(--font-size-md)] text-text hover:bg-column max-[600px]:min-h-10',
          open ? 'border-accent' : 'border-border',
        )}
        onClick={() => setOpen((value) => !value)}
      >
        <ProjectGlyph letter={firstLetter(name)} active size={18} />
        <span className="min-w-0 truncate max-[600px]:max-w-[34vw]">{name}</span>
        <Caret open={open} />
      </button>

      {open && (
        <div
          id={menuId}
          role="menu"
          aria-label="Projects"
          onKeyDown={onMenuKeyDown}
          className="absolute top-[calc(100%+6px)] left-0 z-50 w-[270px] max-w-[calc(100vw-24px)] rounded-xl border border-border bg-surface-raised p-[6px] shadow-raised"
        >
          {projectsQuery.isPending && (
            <p role="status" className="m-0 px-[var(--space-2)] py-[var(--space-2)] text-[length:var(--font-size-sm)] text-text-muted">
              Loading projects…
            </p>
          )}
          {projectsQuery.isError && (
            <p role="alert" className="m-0 px-[var(--space-2)] py-[var(--space-2)] text-[length:var(--font-size-sm)] text-danger">
              Projects could not be loaded.
            </p>
          )}
          {projects.map((project) => {
            const isCurrent = current?.projectId === project.id

            return (
              <button
                key={project.id}
                type="button"
                role="menuitem"
                aria-current={isCurrent ? 'true' : undefined}
                className={clsx(
                  'flex w-full cursor-pointer items-center gap-[var(--space-2)] rounded-lg border-0 px-[var(--space-2)] py-[7px] text-left text-[length:var(--font-size-base)] text-text hover:bg-column max-[600px]:min-h-11',
                  isCurrent ? 'bg-accent-soft' : 'bg-transparent',
                )}
                onClick={() => go(`/projects/${project.id}/board`)}
              >
                <ProjectGlyph letter={firstLetter(project.name)} active={false} size={22} />
                <span className="min-w-0 flex-1 truncate">{project.name}</span>
                <RoleChip role={project.myRole} />
              </button>
            )
          })}
          {projectsQuery.isSuccess && projects.length === 0 && (
            <p className="m-0 px-[var(--space-2)] py-[var(--space-2)] text-[length:var(--font-size-sm)] text-text-muted">You are not in any project yet.</p>
          )}

          <div role="separator" className="mx-[2px] my-[6px] h-px bg-border" />

          <button
            type="button"
            role="menuitem"
            className="flex w-full cursor-pointer items-center gap-[var(--space-2)] rounded-lg border-0 bg-transparent px-[var(--space-2)] py-[7px] text-left text-[length:var(--font-size-base)] text-text hover:bg-column max-[600px]:min-h-11"
            onClick={() => go('/projects')}
          >
            <span aria-hidden="true" className="flex w-[22px] justify-center text-text-muted">
              <svg width="14" height="14" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
                <rect x="2" y="2.5" width="12" height="3" rx="1" />
                <rect x="2" y="7" width="12" height="3" rx="1" />
                <rect x="2" y="11.5" width="12" height="2.5" rx="1" />
              </svg>
            </span>
            All projects
          </button>

          {canCreate && (
            <button
              type="button"
              role="menuitem"
              className="flex w-full cursor-pointer items-center gap-[var(--space-2)] rounded-lg border-0 bg-transparent px-[var(--space-2)] py-[7px] text-left text-[length:var(--font-size-base)] font-semibold text-accent-ink hover:bg-column max-[600px]:min-h-11"
              onClick={() => {
                close(false)
                setCreateOpen(true)
              }}
            >
              <span aria-hidden="true" className="flex w-[22px] justify-center">
                +
              </span>
              New project
            </button>
          )}
        </div>
      )}

      {createOpen && (
        <CreateProjectDialog
          onClose={() => {
            setCreateOpen(false)
            buttonRef.current?.focus()
          }}
          onCreated={(project) => {
            setCreateOpen(false)
            navigate(`/projects/${project.id}/board`)
          }}
        />
      )}
    </div>
  )
}
