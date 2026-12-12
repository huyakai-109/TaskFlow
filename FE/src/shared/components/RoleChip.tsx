import clsx from 'clsx'

import type { ProjectRole } from '../../api/types'

/** The "my role in this project" chip (f12 approved mock, `mgr` / `mem`): Manager in the accent tint, Member neutral. Text always carries the role, colour is never the only signal. */
export function RoleChip({ role, className }: { role: ProjectRole; className?: string }) {
  return (
    <span
      className={clsx(
        'inline-flex shrink-0 items-center rounded-pill px-[9px] text-[length:var(--font-size-xs)] leading-5 font-semibold whitespace-nowrap',
        role === 'Manager' ? 'bg-accent-soft text-accent-ink' : 'border border-border bg-surface-raised text-text-muted',
        className,
      )}
    >
      {role}
    </span>
  )
}
