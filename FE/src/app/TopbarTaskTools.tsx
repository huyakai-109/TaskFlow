import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'

import { BOARD_COLUMNS } from '../api/types'
import { NewTaskDialog } from '../features/board/components/NewTaskDialog'
import { BoardSearch } from '../features/board/components/BoardSearch'
import { Button } from '../shared/components/Button'
import { useBoardQuery } from '../shared/hooks/useBoardQuery'
import { isTypingTarget } from '../shared/lib/isTypingTarget'

/**
 * The topbar's task-side tools: search (`⌘K`), New task and its `C` shortcut.
 * Its own component (f12) so the board query behind search, the shortcut and
 * the New task dialog are mounted only for sessions with `ViewTasks`; the
 * Admin's topbar never renders this, so none of it can fire a task request.
 */
export function TopbarTaskTools() {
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
      <Button
        type="button"
        variant="primary"
        size="sm"
        className="max-[600px]:px-[var(--space-2)]"
        onClick={() => setCreateOpen(true)}
      >
        <span className="max-[480px]:hidden">New task</span>
        <kbd
          aria-hidden="true"
          className="rounded-[5px] bg-[rgba(255,255,255,0.18)] px-[6px] py-[1px] font-mono text-[length:var(--font-size-2xs)] font-normal"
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
