import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'

import { NewTaskDialog } from '../features/board/components/NewTaskDialog'
import { Button } from '../shared/components/Button'
import { PlusIcon } from '../shared/components/LineIcons'
import { useCurrentProject } from '../shared/hooks/useCurrentProject'
import { ProjectContext } from '../shared/lib/projectContext'
import { isTypingTarget } from '../shared/lib/isTypingTarget'

/**
 * The topbar's New task button and its `C` shortcut (a plus icon and the label,
 * icon only at 390px; no key badge). Its own component (f12) so the shortcut and
 * the New task dialog are mounted only when there is a project to act on (the
 * one in the URL, or the sticky last-used one on Home and Profile, shell mock
 * v5); the Admin's topbar never renders this. The search is `TopbarSearch`.
 */
export function TopbarTaskTools() {
  const navigate = useNavigate()
  const [createOpen, setCreateOpen] = useState(false)
  const current = useCurrentProject()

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

  return (
    <>
      <Button
        type="button"
        variant="primary"
        size="sm"
        aria-label="New task"
        iconLeft={<PlusIcon />}
        className="whitespace-nowrap max-[600px]:min-h-10 max-[600px]:min-w-10 max-[600px]:px-[var(--space-2)]"
        onClick={() => setCreateOpen(true)}
      >
        <span className="max-[600px]:hidden">New task</span>
      </Button>

      {createOpen && current !== null && (
        // On Home the project is the sticky one; the dialog is for that project, so it reads it as its own screen's project.
        <ProjectContext.Provider value={{ ...current, sticky: false }}>
          <NewTaskDialog
            onClose={() => setCreateOpen(false)}
            onCreated={(taskId) => {
              setCreateOpen(false)
              navigate(`/tasks/${taskId}`)
            }}
          />
        </ProjectContext.Provider>
      )}
    </>
  )
}
