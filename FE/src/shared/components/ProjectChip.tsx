import { Link } from 'react-router-dom'

interface ProjectChipProps {
  projectId: number
  name: string
  /** Click handler for a chip inside a clickable container (the bell) that must still navigate. */
  onNavigate?: () => void
}

/**
 * The project tag on My tasks rows and bell items (f12 approved mock
 * `docs/design/mocks/f12-projects-mock.html`, section 8): one neutral chip,
 * the same colour for every project so it never competes with status or
 * priority colours, linking to that project's board.
 */
export function ProjectChip({ projectId, name, onNavigate }: ProjectChipProps) {
  return (
    <Link
      to={`/projects/${projectId}/board`}
      title={`Open ${name}`}
      onClick={(event) => {
        event.stopPropagation()
        onNavigate?.()
      }}
      className="inline-flex max-w-[160px] shrink-0 items-center truncate rounded-pill border border-border bg-surface-raised px-[9px] text-[length:var(--font-size-xs)] leading-5 font-medium text-text-muted no-underline hover:text-text"
    >
      <span className="truncate">{name}</span>
    </Link>
  )
}
