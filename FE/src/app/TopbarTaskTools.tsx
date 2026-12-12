import { useEffect, useState } from 'react'
import type { ReactNode } from 'react'
import { useNavigate } from 'react-router-dom'

import { BOARD_COLUMNS } from '../api/types'
import { NewTaskDialog } from '../features/board/components/NewTaskDialog'
import { BoardSearch } from '../features/board/components/BoardSearch'
import { Button } from '../shared/components/Button'
import { useBoardQuery } from '../shared/hooks/useBoardQuery'
import { isTypingTarget } from '../shared/lib/isTypingTarget'

/**
 * The topbar's task-side tools: search (`⌘K`), `middle` (the My tasks link),
 * New task and its `C` shortcut. Its own component (f12) so the board query
 * behind search, the shortcut and the New task dialog are mounted only inside
 * a project; the Admin's topbar never renders this, so none of it can fire a
 * task request. Outside a project (Home level, Profile) only `middle` shows:
 * search and New task need a project to act on (approved shell mock, sections
 * 3, 4 and 6 show them there; not built, see SPEC section 14).
 */
export function TopbarTaskTools({ inProject, middle }: { inProject: boolean; middle: ReactNode }) {
  return (
    <>
      {inProject ? <ProjectTools middle={middle} /> : middle}
    </>
  )
}

function ProjectTools({ middle }: { middle: ReactNode }) {
  const navigate = useNavigate()
  const [createOpen, setCreateOpen] = useState(false)
  const boardQuery = useBoardQuery()

  // `C` new task, scoped here (not to the Board page) so it works from any
  // page (`docs/design/SPEC.md` §3/§6 point 7, layout fix — it used to live
  // only on `BoardPage`). Never fires while typing in a field or while the
  // New task dialog it opens is already up.
  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if (event.key.toLowerCase() !== 'c' || event.metaKey || event.ctrlKey || event.altKey) {
        return
      }

      if (isTypingTarget(event.target) || createOpen) {
        return
      }

      event.preventDefault()
      setCreateOpen(true)
    }

    document.addEventListener('keydown', onKeyDown)
    return () => document.removeEventListener('keydown', onKeyDown)
  }, [createOpen])

  const tasks = BOARD_COLUMNS.flatMap((status) => boardQuery.data?.columns.find((c) => c.status === status)?.items ?? [])
  const mayBeIncomplete = BOARD_COLUMNS.some((status) => {
    const column = boardQuery.data?.columns.find((c) => c.status === status)
    return column?.pagination !== null && column !== undefined && column.items.length < (column.pagination?.totalItems ?? 0)
  })

  return (
    <>
      <div className="max-[440px]:hidden">
        <BoardSearch tasks={tasks} mayBeIncomplete={mayBeIncomplete} />
      </div>
      {middle}
      <Button
        type="button"
        variant="primary"
        size="sm"
        aria-label="New task"
        className="max-[600px]:min-h-10 max-[600px]:min-w-10 max-[600px]:px-[var(--space-2)]"
        onClick={() => setCreateOpen(true)}
      >
        <span className="max-[600px]:hidden">New task</span>
        <span aria-hidden="true" className="hidden text-[18px] leading-none max-[600px]:inline">
          +
        </span>
        <kbd
          aria-hidden="true"
          className="rounded-[5px] bg-[rgba(255,255,255,0.18)] px-[6px] py-[1px] font-mono text-[length:var(--font-size-2xs)] font-normal max-[600px]:hidden"
        >
          C
        </kbd>
      </Button>

      {createOpen && (
        <NewTaskDialog
          onClose={() => setCreateOpen(false)}
          onCreated={(taskId) => {
            setCreateOpen(false)
            navigate(`/tasks/${taskId}`)
          }}
        />
      )}
    </>
  )
}
