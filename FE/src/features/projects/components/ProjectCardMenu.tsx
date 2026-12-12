import { useId, useState } from 'react'

import type { ProjectListItem } from '../../../api/types'
import { useMenu } from '../../../shared/hooks/useMenu'
import { useProjectQuery } from '../../../shared/hooks/useProjectQuery'

import { useLeaveProjectState } from '../hooks/useLeaveProjectState'

import { LeaveProjectDialog, LeaveReason } from './LeaveProjectControl'

/**
 * The "⋯" menu on a project card (f12 approved shell mock, sections 9 and 10):
 * "Leave project" for any role, since a Member has no Members page. For the
 * only Manager it is disabled with the reason as visible text under it. It is
 * a sibling of the card's link, never inside it (a button inside a link is not
 * valid). Keyboard and focus: `useMenu`; the confirmation is the Members page's.
 */
export function ProjectCardMenu({ project }: { project: ProjectListItem }) {
  const { open, setOpen, rootRef, buttonRef, close, onMenuKeyDown } = useMenu()
  const [leaving, setLeaving] = useState(false)
  const { ready, isLastManager } = useLeaveProjectState(project, open || leaving)
  // The confirmation needs the project's concurrency `version`, which the list does not carry; read it as the menu opens.
  useProjectQuery(open || leaving ? project.id : null)
  const menuId = useId()
  const reasonId = useId()
  const disabled = isLastManager || !ready

  return (
    <div ref={rootRef} className="absolute top-[12px] right-[12px] z-10">
      <button
        type="button"
        ref={buttonRef}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? menuId : undefined}
        aria-label={`Actions for ${project.name}`}
        className="flex size-8 cursor-pointer items-center justify-center rounded-lg border-0 bg-transparent text-[18px] leading-none text-text-muted hover:bg-column hover:text-text max-[600px]:size-10"
        onClick={() => setOpen((value) => !value)}
      >
        <span aria-hidden="true">⋯</span>
      </button>

      {open && (
        <div
          id={menuId}
          role="menu"
          aria-label={`Actions for ${project.name}`}
          onKeyDown={onMenuKeyDown}
          className="absolute top-[calc(100%+4px)] right-0 w-[260px] max-w-[calc(100vw-32px)] rounded-xl border border-border bg-surface-raised p-[6px] shadow-raised"
        >
          <button
            type="button"
            role="menuitem"
            aria-disabled={disabled}
            aria-describedby={isLastManager ? reasonId : undefined}
            className="flex w-full cursor-pointer items-center rounded-lg border-0 bg-transparent px-[var(--space-2)] py-[7px] text-left text-[length:var(--font-size-base)] text-text hover:bg-column aria-disabled:cursor-not-allowed aria-disabled:text-text-muted aria-disabled:hover:bg-transparent max-[600px]:min-h-11"
            onClick={() => {
              if (disabled) {
                return
              }

              close(true)
              setLeaving(true)
            }}
          >
            Leave project
          </button>
          {isLastManager && (
            <div className="px-[var(--space-2)] pb-[6px]">
              <LeaveReason id={reasonId} />
            </div>
          )}
        </div>
      )}

      {leaving && <LeaveProjectDialog project={project} onClose={() => setLeaving(false)} onLeft={() => setLeaving(false)} />}
    </div>
  )
}
