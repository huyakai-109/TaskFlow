import clsx from 'clsx'

import type { AccountFilter } from '../utils/accountStatus'

interface AccountFilterChipsProps {
  value: AccountFilter
  counts: Record<AccountFilter, number>
  onChange: (filter: AccountFilter) => void
}

const CHIPS: { filter: AccountFilter; label: string }[] = [
  { filter: 'all', label: 'All' },
  { filter: 'locked', label: 'Locked' },
  { filter: 'deactivated', label: 'Deactivated' },
]

/** All / Locked / Deactivated, counts over the loaded list. Locked uses the warning colour so a locked account is one click away. */
export function AccountFilterChips({ value, counts, onChange }: AccountFilterChipsProps) {
  return (
    <div role="group" aria-label="Filter accounts" className="flex flex-wrap gap-[var(--space-2)]">
      {CHIPS.map(({ filter, label }) => {
        const selected = value === filter
        const warn = filter === 'locked'

        return (
          <button
            key={filter}
            type="button"
            aria-pressed={selected}
            className={clsx(
              'min-h-8 cursor-pointer rounded-pill px-[var(--space-3)] text-[length:var(--font-size-sm)] max-[600px]:min-h-11',
              selected
                ? clsx('border border-transparent font-semibold', warn ? 'bg-warning-surface text-warning' : 'bg-accent-soft text-accent-ink')
                : clsx('border border-border bg-surface', warn ? 'text-warning' : 'text-text-muted'),
            )}
            onClick={() => onChange(filter)}
          >
            {label} {counts[filter]}
          </button>
        )
      })}
    </div>
  )
}
