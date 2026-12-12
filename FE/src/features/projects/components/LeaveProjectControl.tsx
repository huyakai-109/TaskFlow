import { useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useNavigate } from 'react-router-dom'

import type { Project } from '../../../api/types'
import { Button } from '../../../shared/components/Button'
import { useAuthSession } from '../../../shared/hooks/useAuthSession'
import { useCurrentProject } from '../../../shared/hooks/useCurrentProject'
import { projectQueryKey, useProjectQuery } from '../../../shared/hooks/useProjectQuery'
import { clearLastProjectId } from '../../../shared/lib/lastProject'

import { useLeaveProjectState } from '../hooks/useLeaveProjectState'

import { RemoveMemberDialog } from './RemoveMemberDialog'

/** Why "Leave project" is disabled for the only Manager, wherever it shows (the Members page and the project card menu). Visible text, not a tooltip. */
export const ONLY_MANAGER_LEAVE_REASON = 'You are the only Manager. Make someone else a Manager before you leave.'

/** The explanation under a disabled "Leave project": left aligned, about 300px wide, balanced so no word dangles alone on the last line. */
export function LeaveReason({ id }: { id?: string }) {
  return (
    <p id={id} className="m-0 max-w-[300px] text-left text-[length:var(--font-size-xs)] leading-4 text-pretty text-text-muted">
      {ONLY_MANAGER_LEAVE_REASON}
    </p>
  )
}

/** What the leave flow needs of a project: the Projects page's list item is enough, the concurrency `version` is read with `GET projects/{id}`. */
type LeavableProject = Pick<Project, 'id' | 'name' | 'myRole'>

interface LeaveProjectDialogProps {
  project: LeavableProject
  onClose: () => void
  /** Runs after the server confirmed the leave. */
  onLeft?: () => void
}

/** The existing remove-member confirmation, for the caller removing themselves. After leaving, the project is forgotten here. */
export function LeaveProjectDialog({ project, onClose, onLeft }: LeaveProjectDialogProps) {
  const queryClient = useQueryClient()
  const { userId } = useAuthSession()
  const { members } = useLeaveProjectState(project, true)
  const me = members.find((member) => member.userId === userId)
  const projectQuery = useProjectQuery(project.id)

  if (userId === null || projectQuery.data === undefined) {
    return null
  }

  return (
    <RemoveMemberDialog
      projectId={project.id}
      projectName={project.name}
      version={projectQuery.data.version}
      member={{ userId, label: me?.displayName ?? me?.userName ?? 'You' }}
      isSelf
      onClose={onClose}
      onRemoved={() => {
        clearLastProjectId(userId)
        queryClient.removeQueries({ queryKey: projectQueryKey(project.id) })
        onLeft?.()
      }}
    />
  )
}

/**
 * "Leave project" on the Members page (f12 R8: any member may remove
 * themselves). Disabled for the last Manager with the reason shown under the
 * button (R10). After leaving, the user lands on the Projects page.
 */
export function LeaveProjectControl() {
  const current = useCurrentProject()
  const navigate = useNavigate()
  const [open, setOpen] = useState(false)
  const { ready, isLastManager } = useLeaveProjectState(current?.project ?? { id: 0, myRole: 'Member' }, current !== null)

  if (current === null) {
    return null
  }

  return (
    <>
      <div className="flex flex-col items-start gap-[var(--space-1)]">
        <Button type="button" disabled={isLastManager || !ready} aria-describedby={isLastManager ? 'leave-reason' : undefined} onClick={() => setOpen(true)}>
          Leave project
        </Button>
        {isLastManager && <LeaveReason id="leave-reason" />}
      </div>

      {open && <LeaveProjectDialog project={current.project} onClose={() => setOpen(false)} onLeft={() => navigate('/projects', { replace: true })} />}
    </>
  )
}
