import clsx from 'clsx'

import type { TimeEntryKind } from '../../../api/types'

/** Work = `accent-soft`/`accent-ink`; Review = `column`/`text` with a border (SPEC §12.1). Always carries its text. */
export function KindChip({ kind }: { kind: TimeEntryKind }) {
  return (
    <span
      className={clsx(
        'inline-block rounded-pill px-2 text-[length:var(--font-size-xs)] leading-5 font-medium whitespace-nowrap',
        kind === 'Work' ? 'bg-accent-soft text-accent-ink' : 'border border-border bg-column text-text',
      )}
    >
      {kind}
    </span>
  )
}
