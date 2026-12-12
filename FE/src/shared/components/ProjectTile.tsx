import clsx from 'clsx'

import { projectInitials, projectTileIndex } from '../lib/projectTile'

interface ProjectTileProps {
  projectId: number
  name: string
  /** Size and radius classes; the colour and letters are not the caller's choice. */
  className?: string
}

/** The project's tile: initials on the project's stable colour (`--project-N-*`), the same on every screen. */
export function ProjectTile({ projectId, name, className }: ProjectTileProps) {
  const index = projectTileIndex(projectId)

  return (
    <span
      aria-hidden="true"
      className={clsx('flex shrink-0 items-center justify-center font-bold', className)}
      style={{ backgroundColor: `var(--project-${index}-bg)`, color: `var(--project-${index}-ink)` }}
    >
      {projectInitials(name)}
    </span>
  )
}
