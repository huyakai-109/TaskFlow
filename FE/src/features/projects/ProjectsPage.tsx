import { useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'

import { describeError } from '../../api/errorMessages'
import { Button } from '../../shared/components/Button'
import { RoleChip } from '../../shared/components/RoleChip'
import { useHasPermission } from '../../shared/hooks/useHasPermission'
import { useProjectsQuery } from '../../shared/hooks/useProjectsQuery'

import { CreateProjectDialog } from './components/CreateProjectDialog'

/**
 * The Projects page (f12 §11; approved mock `docs/design/mocks/f12-projects-mock.html`
 * sections 2 and 10): the landing page for every non-Admin user. One row per
 * project of mine, opening its board; "Create project" only with the system
 * `CreateProjects` permission (the token, not a project permission: there is no
 * project yet). Below 601px each row is a card (the same `<table>` elements
 * restyled, like Accounts), so there is one set of controls in the DOM.
 */
export function ProjectsPage() {
  const navigate = useNavigate()
  const projectsQuery = useProjectsQuery()
  const canCreate = useHasPermission('CreateProjects')
  const [createOpen, setCreateOpen] = useState(false)
  const projects = projectsQuery.data ?? []

  return (
    <section className="flex flex-col gap-[var(--space-4)]">
      <div className="flex items-center justify-between gap-[var(--space-3)]">
        <h1 className="m-0 text-[length:var(--font-size-display)] font-semibold">Projects</h1>
        {canCreate && (
          <Button type="button" variant="primary" className="max-[600px]:hidden" onClick={() => setCreateOpen(true)}>
            Create project
          </Button>
        )}
      </div>

      {canCreate && (
        <Button type="button" variant="primary" size="lg" className="min-[601px]:hidden" onClick={() => setCreateOpen(true)}>
          Create project
        </Button>
      )}

      {projectsQuery.isPending && (
        <p role="status" className="text-[length:var(--font-size-sm)] text-text-muted">
          Loading projects…
        </p>
      )}

      {projectsQuery.isError && (
        <div role="alert" className="flex flex-col items-start gap-[var(--space-3)] rounded-md border border-danger-border bg-danger-surface p-[var(--space-4)] text-danger">
          <p className="m-0">{describeError(projectsQuery.error)}</p>
          <Button type="button" size="sm" onClick={() => projectsQuery.refetch()}>
            Try again
          </Button>
        </div>
      )}

      {projectsQuery.isSuccess && projects.length === 0 && (
        <div className="rounded-xl border border-dashed border-dashed-border px-[var(--space-4)] py-[var(--space-6)] text-center text-text-muted">
          <p className="m-0 mb-[var(--space-1)] text-[length:var(--font-size-lg)] font-semibold text-text">You&rsquo;re not in any project yet</p>
          <p className="m-0">Ask a project manager to add you.</p>
          {canCreate && (
            <>
              <p className="m-0">If you may create projects, start one here.</p>
              <Button type="button" variant="primary" className="mt-[var(--space-3)]" onClick={() => setCreateOpen(true)}>
                Create project
              </Button>
            </>
          )}
        </div>
      )}

      {projectsQuery.isSuccess && projects.length > 0 && (
        <table className="w-full table-fixed border-collapse text-[length:var(--font-size-base)] max-[600px]:block">
          <thead className="max-[600px]:sr-only">
            <tr className="border-b border-border text-left text-text-muted">
              <th className="w-[46%] py-[var(--space-2)] pr-[var(--space-2)] font-medium">Project</th>
              <th className="w-[16%] py-[var(--space-2)] pr-[var(--space-2)] font-medium">My role</th>
              <th className="w-[16%] py-[var(--space-2)] pr-4 text-right font-medium">Members</th>
              <th className="w-[22%] py-[var(--space-2)] pr-4 text-right font-medium">Open tasks</th>
            </tr>
          </thead>
          <tbody className="max-[600px]:flex max-[600px]:flex-col max-[600px]:gap-[var(--space-2)]">
            {projects.map((project) => (
              <tr
                key={project.id}
                className="cursor-pointer border-b border-border align-middle hover:bg-column max-[600px]:grid max-[600px]:grid-cols-[minmax(0,1fr)_auto] max-[600px]:gap-x-[var(--space-2)] max-[600px]:gap-y-[var(--space-1)] max-[600px]:rounded-xl max-[600px]:border max-[600px]:bg-surface max-[600px]:p-[var(--space-3)]"
                onClick={() => navigate(`/projects/${project.id}/board`)}
              >
                <td className="py-[var(--space-3)] pr-[var(--space-2)] max-[600px]:col-start-1 max-[600px]:row-start-1 max-[600px]:min-w-0 max-[600px]:p-0">
                  <Link
                    to={`/projects/${project.id}/board`}
                    className="block truncate font-semibold text-text no-underline hover:underline max-[600px]:flex max-[600px]:min-h-10 max-[600px]:items-center"
                    onClick={(event) => event.stopPropagation()}
                  >
                    {project.name}
                  </Link>
                  <span className="block truncate text-[length:var(--font-size-xs)] leading-4 text-text-muted max-[600px]:col-span-2 max-[600px]:-mt-1">
                    {project.description !== null && project.description.trim() !== '' ? project.description : '—'}
                  </span>
                </td>
                <td className="py-[var(--space-3)] pr-[var(--space-2)] max-[600px]:col-start-2 max-[600px]:row-start-1 max-[600px]:p-0">
                  <RoleChip role={project.myRole} />
                </td>
                <td className="py-[var(--space-3)] pr-4 text-right tabular-nums max-[600px]:col-start-1 max-[600px]:row-start-2 max-[600px]:p-0 max-[600px]:text-left max-[600px]:text-[length:var(--font-size-xs)] max-[600px]:text-text-muted">
                  {project.memberCount}
                  <span className="min-[601px]:hidden"> {project.memberCount === 1 ? 'member' : 'members'}</span>
                </td>
                <td className="py-[var(--space-3)] pr-4 text-right tabular-nums max-[600px]:col-start-2 max-[600px]:row-start-2 max-[600px]:p-0 max-[600px]:text-right max-[600px]:text-[length:var(--font-size-xs)] max-[600px]:text-text-muted">
                  {project.openTaskCount}
                  <span className="min-[601px]:hidden"> open {project.openTaskCount === 1 ? 'task' : 'tasks'}</span>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {createOpen && (
        <CreateProjectDialog
          onClose={() => setCreateOpen(false)}
          onCreated={(project) => {
            setCreateOpen(false)
            navigate(`/projects/${project.id}/board`)
          }}
        />
      )}
    </section>
  )
}
