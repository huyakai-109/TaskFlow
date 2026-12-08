import clsx from 'clsx'
import { useEffect, useRef, useState } from 'react'

export interface OverflowMenuItem {
  key: string
  label: string
  onSelect: () => void
  /** `danger` colours a destructive item (Delete); the menu still opens a confirmation. */
  tone?: 'danger'
}

interface OverflowMenuProps {
  items: OverflowMenuItem[]
  /** Falls back to "More actions" — every caller so far wants that one name, kept a prop rather than hardcoded so a future caller isn't stuck with it. */
  label?: string
}

/**
 * A small "⋯" overflow menu — row actions that don't fit (or shouldn't all
 * read as equally important) next to a row's one primary button. Follows the
 * same popover shape already repeated three times in this codebase
 * (`CardMoveAction`, `SortMenu`, `ExportMenu`): a trigger button plus a
 * `role="menu"` popover, click-outside and Esc close, arrow-key roving focus,
 * closing returns focus to the trigger. Generic over `{ label, onSelect }`
 * rather than coupling to moves (`CardMoveAction`) or sort options
 * (`SortMenu`) — `My tasks`' "Your reviews" row (f11, SPEC §12.3) is its
 * first use, for "Send back for rework"/"Step off review".
 */
export function OverflowMenu({ items, label = 'More actions' }: OverflowMenuProps) {
  const [open, setOpen] = useState(false)
  const [activeIndex, setActiveIndex] = useState(0)
  const containerRef = useRef<HTMLDivElement>(null)
  const triggerRef = useRef<HTMLButtonElement>(null)
  const itemRefs = useRef<(HTMLButtonElement | null)[]>([])

  useEffect(() => {
    if (!open) {
      return
    }

    function onPointerDown(event: PointerEvent) {
      if (event.target instanceof Node && containerRef.current?.contains(event.target) === false) {
        setOpen(false)
      }
    }

    function onKeyDown(event: KeyboardEvent) {
      if (event.key === 'Escape') {
        event.preventDefault()
        setOpen(false)
        triggerRef.current?.focus()
        return
      }

      if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
        event.preventDefault()
        setActiveIndex((index) => {
          const next = event.key === 'ArrowDown' ? (index + 1) % items.length : (index - 1 + items.length) % items.length
          itemRefs.current[next]?.focus()
          return next
        })
      }
    }

    document.addEventListener('pointerdown', onPointerDown)
    document.addEventListener('keydown', onKeyDown)
    return () => {
      document.removeEventListener('pointerdown', onPointerDown)
      document.removeEventListener('keydown', onKeyDown)
    }
  }, [open, items.length])

  useEffect(() => {
    if (open) {
      itemRefs.current[0]?.focus()
    }
  }, [open])

  if (items.length === 0) {
    return null
  }

  return (
    <div ref={containerRef} className="relative shrink-0">
      <button
        type="button"
        ref={triggerRef}
        aria-label={label}
        aria-haspopup="menu"
        aria-expanded={open}
        className="inline-flex size-8 shrink-0 cursor-pointer items-center justify-center rounded-md border border-border bg-surface text-text-muted hover:bg-column hover:text-text"
        onClick={() => {
          setActiveIndex(0)
          setOpen((value) => !value)
        }}
      >
        <span aria-hidden="true">⋯</span>
      </button>

      {open && (
        <ul
          role="menu"
          aria-label={label}
          className="absolute top-[calc(100%+4px)] right-0 z-50 m-0 min-w-[200px] list-none rounded-md border border-border bg-surface-raised p-[var(--space-1)] shadow-raised"
        >
          {items.map((item, index) => (
            <li key={item.key} role="none">
              <button
                type="button"
                role="menuitem"
                ref={(el) => {
                  itemRefs.current[index] = el
                }}
                tabIndex={activeIndex === index ? 0 : -1}
                className={clsx(
                  'flex w-full cursor-pointer items-center rounded-sm border-0 bg-transparent px-[var(--space-2)] py-[var(--space-2)] text-left text-[length:var(--font-size-sm)] hover:bg-accent-soft',
                  item.tone === 'danger' ? 'text-danger' : 'text-text hover:text-accent-ink',
                )}
                onClick={() => {
                  setOpen(false)
                  triggerRef.current?.focus()
                  item.onSelect()
                }}
              >
                {item.label}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
