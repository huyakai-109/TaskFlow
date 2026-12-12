import clsx from 'clsx'
import { useEffect, useId, useRef, useState } from 'react'
import type { KeyboardEvent } from 'react'
import { useNavigate } from 'react-router-dom'

import { CreateProjectDialog } from '../features/projects/components/CreateProjectDialog'
import { RoleChip } from '../shared/components/RoleChip'
import { useCurrentProject } from '../shared/hooks/useCurrentProject'
import { useHasPermission } from '../shared/hooks/useHasPermission'
import { useProjectsQuery } from '../shared/hooks/useProjectsQuery'

function Caret({ open }: { open: boolean }) {
  return (
    <svg aria-hidden="true" width="14" height="14" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round" className={clsx('shrink-0 text-text-muted', open && 'rotate-180')}>
      <path d="m4 6 4 4 4-4" />
    </svg>
  )
}

function ProjectGlyph({ letter, active }: { letter: string; active: boolean }) {
  return (
    <span
      aria-hidden="true"
      className={clsx(
        'flex shrink-0 items-center justify-center font-bold',
        active ? 'size-7 rounded-lg bg-accent text-[length:var(--font-size-base)] text-on-accent' : 'size-[22px] rounded-md border border-border bg-surface-raised text-[length:var(--font-size-xs)] text-text',
      )}
    >
      {letter}
    </span>
  )
}

function firstLetter(name: string): string {
  return name.trim().charAt(0).toUpperCase() || '?'
}

interface ProjectSwitcherProps {
  collapsed?: boolean
  /** In the mobile drawer the menu sits in the flow (pushes the nav down) instead of floating over the page. */
  inline?: boolean
  onNavigate?: () => void
}

/**
 * The project switcher at the top of the sidebar (f12 §11, approved mock
 * `docs/design/mocks/f12-projects-mock.html` sections 1 and 10). Closed it shows
 * the current project and my role in it; open it lists only my projects with
 * their role chips, "All projects", and "New project" only with the system
 * `CreateProjects` permission.
 *
 * Keyboard: Enter or Space (the button's own click) opens it and focuses the
 * current project; ArrowUp/ArrowDown/Home/End move between items; Enter picks;
 * Escape closes and returns focus to the button; Tab closes. Items are
 * `menuitem`s inside a `menu`.
 */
export function ProjectSwitcher({ collapsed = false, inline = false, onNavigate }: ProjectSwitcherProps) {
  const navigate = useNavigate()
  const current = useCurrentProject()
  const projectsQuery = useProjectsQuery()
  const canCreate = useHasPermission('CreateProjects')
  const [open, setOpen] = useState(false)
  const [createOpen, setCreateOpen] = useState(false)
  const rootRef = useRef<HTMLDivElement>(null)
  const buttonRef = useRef<HTMLButtonElement>(null)
  const movedRef = useRef(false)
  const menuId = useId()
  const projects = projectsQuery.data ?? []

  const currentName = current?.project.name ?? null

  useEffect(() => {
    if (!open) {
      return
    }

    function onPointerDown(event: PointerEvent) {
      if (event.target instanceof Node && rootRef.current?.contains(event.target) !== true) {
        setOpen(false)
      }
    }

    document.addEventListener('pointerdown', onPointerDown)
    return () => document.removeEventListener('pointerdown', onPointerDown)
  }, [open])

  // Focus the current project's item (or the first one) when the menu opens,
  // and again when the project list arrives after it was opened early, unless
  // the user has already moved within the menu.
  useEffect(() => {
    if (!open) {
      movedRef.current = false
      return
    }

    if (movedRef.current) {
      return
    }

    const items = rootRef.current?.querySelectorAll<HTMLElement>('[role="menuitem"]')
    const active = rootRef.current?.querySelector<HTMLElement>('[role="menuitem"][aria-current="true"]')
    ;(active ?? items?.[0])?.focus()
  }, [open, projects.length])

  function close(returnFocus: boolean) {
    setOpen(false)

    if (returnFocus) {
      buttonRef.current?.focus()
    }
  }

  function onMenuKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    const items = Array.from(event.currentTarget.querySelectorAll<HTMLElement>('[role="menuitem"]'))
    const index = items.indexOf(document.activeElement as HTMLElement)

    if (['ArrowDown', 'ArrowUp', 'Home', 'End'].includes(event.key)) {
      movedRef.current = true
    }

    if (event.key === 'ArrowDown') {
      event.preventDefault()
      items[(index + 1) % items.length]?.focus()
    } else if (event.key === 'ArrowUp') {
      event.preventDefault()
      items[(index - 1 + items.length) % items.length]?.focus()
    } else if (event.key === 'Home') {
      event.preventDefault()
      items[0]?.focus()
    } else if (event.key === 'End') {
      event.preventDefault()
      items[items.length - 1]?.focus()
    } else if (event.key === 'Escape') {
      event.preventDefault()
      event.stopPropagation()
      close(true)
    } else if (event.key === 'Tab') {
      setOpen(false)
    }
  }

  function go(path: string) {
    close(false)
    onNavigate?.()
    navigate(path)
  }

  const title = currentName ?? 'All projects'
  const subtitle =
    current !== null
      ? `You are ${current.project.myRole}`
      : projectsQuery.isSuccess
        ? `${projects.length} ${projects.length === 1 ? 'project' : 'projects'}`
        : ' '

  return (
    <div ref={rootRef} className="relative">
      <button
        type="button"
        ref={buttonRef}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? menuId : undefined}
        aria-label={collapsed ? `Project: ${title}` : undefined}
        className={clsx(
          'flex w-full cursor-pointer items-center gap-[var(--space-2)] rounded-[10px] border bg-surface-raised p-[var(--space-2)] text-left text-text hover:bg-column max-[600px]:min-h-11',
          open ? 'border-accent' : 'border-border',
          collapsed && 'justify-center p-[var(--space-1)]',
        )}
        onClick={() => setOpen((value) => !value)}
      >
        {currentName !== null ? (
          <ProjectGlyph letter={firstLetter(currentName)} active />
        ) : (
          <span aria-hidden="true" className="flex size-7 shrink-0 items-center justify-center rounded-lg border border-border bg-surface-raised text-text-muted">
            <svg width="14" height="14" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
              <rect x="2" y="2.5" width="12" height="3" rx="1" />
              <rect x="2" y="7" width="12" height="3" rx="1" />
              <rect x="2" y="11.5" width="12" height="2.5" rx="1" />
            </svg>
          </span>
        )}
        {!collapsed && (
          <>
            <span className="flex min-w-0 flex-1 flex-col">
              <span className="truncate text-[length:var(--font-size-base)] font-semibold">{title}</span>
              <span className="text-[length:var(--font-size-xs)] leading-4 text-text-muted">{subtitle}</span>
            </span>
            <Caret open={open} />
          </>
        )}
      </button>

      {open && (
        <div
          id={menuId}
          role="menu"
          aria-label="Projects"
          onKeyDown={onMenuKeyDown}
          className={clsx(
            'z-50 rounded-xl border border-border bg-surface-raised p-[6px] shadow-raised',
            inline ? 'mt-[var(--space-2)]' : 'absolute top-[calc(100%+6px)] left-0 w-[260px]',
          )}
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
                <ProjectGlyph letter={firstLetter(project.name)} active={false} />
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
            onNavigate?.()
            navigate(`/projects/${project.id}/board`)
          }}
        />
      )}
    </div>
  )
}
