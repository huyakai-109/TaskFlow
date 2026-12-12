import { useQueryClient } from '@tanstack/react-query'
import clsx from 'clsx'
import { Fragment, useEffect, useId, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import { useNavigate } from 'react-router-dom'

import type { ProjectListItem, TaskSearchItem } from '../api/types'
import { ClockIcon, SettingsIcon } from '../shared/components/LineIcons'
import { RoleChip } from '../shared/components/RoleChip'
import { useCurrentProject, useProjectPermission } from '../shared/hooks/useCurrentProject'
import { PROJECTS_QUERY_KEY, useProjectsQuery } from '../shared/hooks/useProjectsQuery'
import { ApiError } from '../api/client'
import { useTaskSearchQuery } from '../shared/hooks/useTaskSearchQuery'
import { STATUS_LABELS } from '../shared/lib/statusLabels'

import { BoardIcon, MembersIcon, MyTasksIcon, ProjectsIcon, ReportsIcon, TeamCapacityIcon } from './Sidebar'
import { buildPageEntries, matchesQuery, splitMatch } from './searchEntries'
import type { PageEntry } from './searchEntries'

/** Waits this long after the last keystroke before asking the server. */
export const SEARCH_DEBOUNCE_MS = 250
/** The server is asked only from this many characters; pages and projects match from the first. */
export const TASK_SEARCH_MIN_CHARS = 2
const MAX_QUERY_LENGTH = 100

type Option =
  | { id: string; kind: 'task'; task: TaskSearchItem }
  | { id: string; kind: 'page'; page: PageEntry }
  | { id: string; kind: 'project'; project: ProjectListItem }

const PAGE_ICONS: Record<string, () => ReactNode> = {
  board: BoardIcon,
  overdue: ClockIcon,
  'team-capacity': TeamCapacityIcon,
  reports: ReportsIcon,
  members: MembersIcon,
  settings: SettingsIcon,
  'my-tasks': MyTasksIcon,
  'all-projects': ProjectsIcon,
}

function RowIcon({ children }: { children: ReactNode }) {
  return (
    <span aria-hidden="true" className="inline-flex shrink-0 text-text-muted">
      {children}
    </span>
  )
}

function Highlight({ text, query }: { text: string; query: string }) {
  return (
    <>
      {splitMatch(text, query).map((part, index) => (part.bold ? <strong key={index}>{part.text}</strong> : <Fragment key={index}>{part.text}</Fragment>))}
    </>
  )
}

function GroupHeading({ id, children }: { id: string; children: ReactNode }) {
  return (
    <div id={id} role="presentation" className="px-[var(--space-3)] pt-[var(--space-2)] pb-[2px] text-[length:var(--font-size-2xs)] font-semibold tracking-[0.44px] text-text-muted uppercase">
      {children}
    </div>
  )
}

function Row({ option, active, onPick, onHover, children }: { option: Option; active: boolean; onPick: () => void; onHover: () => void; children: ReactNode }) {
  return (
    <div
      id={option.id}
      role="option"
      aria-selected={active}
      className={clsx('flex cursor-pointer items-center gap-[var(--space-2)] rounded-md px-[var(--space-3)] py-[7px] text-[length:var(--font-size-sm)] text-text', active ? 'bg-accent-soft' : 'hover:bg-column')}
      // Keep focus in the input while a row is pressed.
      onMouseDown={(event) => event.preventDefault()}
      onClick={onPick}
      onMouseMove={onHover}
    >
      {children}
    </div>
  )
}

const noteClass = 'm-0 px-[var(--space-3)] py-[7px] text-[length:var(--font-size-sm)] text-text-muted'

/**
 * The topbar search (f12 approved shell mock, section 12): "Search or jump to…".
 * One box, three groups in a listbox:
 * - Tasks in the current project (the URL's, else the sticky last-used one):
 *   debounced, from two characters, asked of
 *   `GET projects/{id}/tasks/search` (title or #id, 5 rows). Hidden when there
 *   is no current project.
 * - Pages: the current project's navigation as this caller sees it, plus My
 *   tasks and All projects, matched on the label.
 * - Projects: my projects (the list the switcher already caches), picking one
 *   opens its Board like the switcher does.
 * Ctrl/Cmd+K focuses it. Combobox + listbox with `aria-activedescendant`; focus
 * never leaves the input. ArrowUp/Down move across groups (the first row is
 * highlighted), Enter opens, Esc clears and closes, Tab closes.
 */
export function TopbarSearch() {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const current = useCurrentProject()
  const canManage = useProjectPermission('ManageProjectMembers')
  const projectsQuery = useProjectsQuery()
  const inputRef = useRef<HTMLInputElement>(null)
  const containerRef = useRef<HTMLDivElement>(null)
  const refreshedRef = useRef(false)
  const listId = useId()
  const [query, setQuery] = useState('')
  const [debounced, setDebounced] = useState('')
  const [open, setOpen] = useState(false)
  const [cursor, setCursor] = useState<{ key: string; index: number }>({ key: '', index: 0 })

  const term = query.trim()
  const projectId = current?.projectId ?? null
  const taskTermReady = projectId !== null && term.length >= TASK_SEARCH_MIN_CHARS
  const taskQuery = useTaskSearchQuery(projectId, term, taskTermReady && debounced === term)
  const tasksWaiting = taskTermReady && (debounced !== term || taskQuery.isFetching)
  // Only the not-found answer (a removed member, a vanished project) reads as "no results"; a 403 or anything else is an error row.
  const tasksGone = taskQuery.isError && taskQuery.error instanceof ApiError && taskQuery.error.errorCode !== null && taskQuery.error.errorCode.endsWith('.NotFound')
  const tasksFailed = taskQuery.isError && !tasksGone && taskTermReady && debounced === term

  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(term), SEARCH_DEBOUNCE_MS)
    return () => window.clearTimeout(timer)
  }, [term])

  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k') {
        event.preventDefault()
        inputRef.current?.focus()
        inputRef.current?.select()
      }
    }

    function onPointerDown(event: PointerEvent) {
      if (event.target instanceof Node && containerRef.current?.contains(event.target) === false) {
        setOpen(false)
      }
    }

    document.addEventListener('keydown', onKeyDown)
    document.addEventListener('pointerdown', onPointerDown)
    return () => {
      document.removeEventListener('keydown', onKeyDown)
      document.removeEventListener('pointerdown', onPointerDown)
    }
  }, [])

  // "Not found" for my own current project means my membership changed: show no results and refresh the list the switcher uses (once per such answer).
  useEffect(() => {
    if (tasksGone && !refreshedRef.current) {
      refreshedRef.current = true
      void queryClient.invalidateQueries({ queryKey: PROJECTS_QUERY_KEY })
    }

    if (!tasksGone) {
      refreshedRef.current = false
    }
  }, [tasksGone, queryClient])

  const taskRows = taskTermReady && debounced === term && !taskQuery.isError ? (taskQuery.data ?? []) : []
  const pageRows = buildPageEntries({ project: current === null ? null : { id: current.projectId, name: current.project.name, canManage } }).filter((page) =>
    matchesQuery(page.label, term),
  )
  const projectRows = (projectsQuery.data ?? []).filter((project) => matchesQuery(project.name, term))

  const options: Option[] = []
  taskRows.forEach((task) => options.push({ id: `${listId}-task-${task.id}`, kind: 'task', task }))
  pageRows.forEach((page) => options.push({ id: `${listId}-page-${page.key}`, kind: 'page', page }))
  projectRows.forEach((project) => options.push({ id: `${listId}-project-${project.id}`, kind: 'project', project }))

  const listKey = options.map((option) => option.id).join('|')
  const activeIndex = cursor.key === listKey ? Math.min(cursor.index, options.length - 1) : 0
  const activeOption = options[activeIndex] ?? null

  const showList = open && term.length > 0
  const showTasksGroup = current !== null && (tasksWaiting || tasksFailed || taskRows.length > 0)
  const noResults = options.length === 0 && !tasksWaiting && !tasksFailed

  function move(index: number) {
    setCursor({ key: listKey, index })
  }

  function reset() {
    setQuery('')
    setDebounced('')
    setOpen(false)
  }

  function pick(option: Option) {
    reset()
    if (option.kind === 'task') {
      navigate(`/tasks/${option.task.id}`)
    } else if (option.kind === 'page') {
      navigate(option.page.to)
    } else {
      navigate(`/projects/${option.project.id}/board`)
    }
  }

  function optionRow(option: Option) {
    const active = activeOption?.id === option.id
    const index = options.indexOf(option)

    return (
      <Row key={option.id} option={option} active={active} onPick={() => pick(option)} onHover={() => move(index)}>
        {option.kind === 'task' && (
          <>
            <RowIcon>
              <ClockIcon />
            </RowIcon>
            <span className="min-w-0 truncate">
              <Highlight text={option.task.title} query={term} />
            </span>
            <span className="shrink-0 font-mono text-[length:var(--font-size-xs)] text-text-muted">
              #<Highlight text={String(option.task.id)} query={term.replace(/^#/, '')} />
            </span>
            <span className="ml-auto shrink-0 rounded-pill border border-border bg-surface-raised px-[8px] text-[length:var(--font-size-xs)] leading-5 whitespace-nowrap text-text-muted">
              {STATUS_LABELS[option.task.status]}
            </span>
          </>
        )}
        {option.kind === 'page' && (
          <>
            <RowIcon>{(() => {
              const Icon = PAGE_ICONS[option.page.key]
              return <Icon />
            })()}</RowIcon>
            <span className="min-w-0 truncate">
              <Highlight text={option.page.label} query={term} />
            </span>
            {option.page.projectName !== null && <span className="min-w-0 truncate text-[length:var(--font-size-xs)] text-text-muted">{option.page.projectName}</span>}
          </>
        )}
        {option.kind === 'project' && (
          <>
            <RowIcon>
              <ProjectsIcon />
            </RowIcon>
            <span className="min-w-0 truncate">
              <Highlight text={option.project.name} query={term} />
            </span>
            <span className="shrink-0 text-[length:var(--font-size-xs)] text-text-muted">switch project</span>
            <RoleChip role={option.project.myRole} className="ml-auto" />
          </>
        )}
      </Row>
    )
  }

  const tasksHeadingId = `${listId}-tasks`
  const pagesHeadingId = `${listId}-pages`
  const projectsHeadingId = `${listId}-projects`

  return (
    <div ref={containerRef} className="relative w-[260px] max-[600px]:w-full">
      <label htmlFor={`${listId}-input`} className="sr-only">
        Search tasks, pages and projects
      </label>
      <div className="flex min-h-9 items-center gap-[var(--space-2)] rounded-control-lg border border-border bg-surface px-[var(--space-3)]">
        <svg aria-hidden="true" width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round">
          <circle cx="11" cy="11" r="7" />
          <path d="m21 21-4.3-4.3" />
        </svg>
        <input
          id={`${listId}-input`}
          ref={inputRef}
          type="text"
          role="combobox"
          aria-expanded={showList}
          aria-controls={showList ? `${listId}-list` : undefined}
          aria-autocomplete="list"
          aria-activedescendant={showList && activeOption !== null ? activeOption.id : undefined}
          autoComplete="off"
          maxLength={MAX_QUERY_LENGTH}
          placeholder="Search or jump to…"
          className="min-w-0 flex-1 border-0 bg-transparent text-[length:var(--font-size-sm)] text-text outline-none"
          value={query}
          onChange={(event) => {
            setQuery(event.target.value)
            setOpen(true)
          }}
          onFocus={() => setOpen(true)}
          onKeyDown={(event) => {
            if (event.key === 'Escape') {
              if (query.length > 0 || open) {
                // Clear and close; focus stays in the box, a second Esc leaves it.
                event.stopPropagation()
                reset()
              } else {
                inputRef.current?.blur()
              }
            } else if (event.key === 'Tab') {
              setOpen(false)
            } else if (event.key === 'ArrowDown' && options.length > 0) {
              event.preventDefault()
              setOpen(true)
              move((activeIndex + 1) % options.length)
            } else if (event.key === 'ArrowUp' && options.length > 0) {
              event.preventDefault()
              setOpen(true)
              move((activeIndex - 1 + options.length) % options.length)
            } else if (event.key === 'Enter' && showList && activeOption !== null) {
              event.preventDefault()
              pick(activeOption)
            }
          }}
        />
      </div>

      {showList && (
        <div
          id={`${listId}-list`}
          role="listbox"
          aria-label="Search results"
          className="absolute top-[calc(100%+4px)] left-0 z-50 max-h-[420px] w-[420px] max-w-[calc(100vw-24px)] overflow-y-auto rounded-xl border border-border bg-surface-raised p-[6px] shadow-raised"
        >
          {showTasksGroup && current !== null && (
            <div role="group" aria-labelledby={tasksHeadingId}>
              <GroupHeading id={tasksHeadingId}>Tasks in {current.project.name}</GroupHeading>
              {tasksWaiting && taskRows.length === 0 && (
                <p role="status" className={noteClass}>
                  Searching tasks…
                </p>
              )}
              {tasksFailed && (
                <p role="alert" className={noteClass}>
                  Tasks could not be searched. Try again.
                </p>
              )}
              {options.filter((option) => option.kind === 'task').map(optionRow)}
            </div>
          )}
          {pageRows.length > 0 && (
            <div role="group" aria-labelledby={pagesHeadingId}>
              <GroupHeading id={pagesHeadingId}>Pages</GroupHeading>
              {options.filter((option) => option.kind === 'page').map(optionRow)}
            </div>
          )}
          {projectRows.length > 0 && (
            <div role="group" aria-labelledby={projectsHeadingId}>
              <GroupHeading id={projectsHeadingId}>Projects</GroupHeading>
              {options.filter((option) => option.kind === 'project').map(optionRow)}
            </div>
          )}
          {noResults && (
            <p role="status" className={noteClass}>
              No results
            </p>
          )}
          {options.length > 0 && (
            <p className="m-0 border-t border-border px-[var(--space-3)] pt-[6px] pb-[2px] text-[length:var(--font-size-xs)] text-text-muted max-[600px]:hidden">
              ↑↓ to move · Enter to open · Esc to close
            </p>
          )}
        </div>
      )}
    </div>
  )
}
