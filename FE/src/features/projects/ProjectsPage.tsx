import { useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'

import { describeError } from '../../api/errorMessages'
import { Button } from '../../shared/components/Button'
import { PlusIcon } from '../../shared/components/LineIcons'
import { RoleChip } from '../../shared/components/RoleChip'
import { useHasPermission } from '../../shared/hooks/useHasPermission'
import { useProjectsQuery } from '../../shared/hooks/useProjectsQuery'

import { ProjectCardMenu } from './components/ProjectCardMenu'
import { CreateProjectDialog } from './components/CreateProjectDialog'

/**
 * The Projects page (f12 approved shell mock
 * `docs/design/mocks/f12-projects-shell-mock.html`, sections 3 and 6; it
 * supersedes the first mock's table): one card per project of mine, opening its
 * board, with the tile, name, description, my role and "N members · M open".
 * "Create project" only with the system `CreateProjects` permission (the token,
 * not a project permission: there is no project yet). The empty state is the
 * one for a user with no project.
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
        {canCreate && projectsQuery.isSuccess && projects.length > 0 && (
          <Button type="button" variant="primary" iconLeft={<PlusIcon />} className="whitespace-nowrap max-[600px]:min-h-11" onClick={() => setCreateOpen(true)}>
            Create project
          </Button>
        )}
      </div>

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
              <Button type="button" variant="primary" iconLeft={<PlusIcon />} className="mt-[var(--space-3)]" onClick={() => setCreateOpen(true)}>
                Create project
              </Button>
            </>
          )}
        </div>
      )}

      {projectsQuery.isSuccess && projects.length > 0 && (
        <ul className="m-0 grid list-none grid-cols-[repeat(auto-fill,minmax(250px,1fr))] gap-[14px] p-0 max-[600px]:grid-cols-1">
          {projects.map((project) => (
            <li key={project.id} className="relative min-w-0">
              <Link
                to={`/projects/${project.id}/board`}
                className="flex min-h-[130px] flex-col justify-between gap-[var(--space-4)] rounded-xl border border-border bg-surface p-[16px] text-text no-underline hover:bg-column"
              >
                <span className="flex items-center gap-[12px]">
                  <span
                    aria-hidden="true"
                    className="flex size-10 shrink-0 items-center justify-center rounded-[10px] bg-accent text-[18px] font-bold text-on-accent"
                  >
                    {project.name.trim().charAt(0).toUpperCase() || '?'}
                  </span>
                  <span className="flex min-w-0 flex-col">
                    <span className="truncate font-semibold">{project.name}</span>
                    <span className="truncate text-[length:var(--font-size-xs)] leading-4 text-text-muted">
                      {project.description !== null && project.description.trim() !== '' ? project.description : '—'}
                    </span>
                  </span>
                </span>
                <span className="flex flex-wrap items-center gap-[var(--space-2)]">
                  <RoleChip role={project.myRole} />
                  <span className="text-[length:var(--font-size-xs)] text-text-muted">
                    {project.memberCount} {project.memberCount === 1 ? 'member' : 'members'} · {project.openTaskCount} open
                  </span>
                </span>
              </Link>
              <ProjectCardMenu project={project} />
            </li>
          ))}
        </ul>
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
