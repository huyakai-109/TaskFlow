import { useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useNavigate } from 'react-router-dom'

import { Button } from '../../../shared/components/Button'
import { useAuthSession } from '../../../shared/hooks/useAuthSession'
import { useCurrentProject } from '../../../shared/hooks/useCurrentProject'
import { useProjectMembersQuery } from '../../../shared/hooks/useProjectMembersQuery'
import { projectQueryKey } from '../../../shared/hooks/useProjectQuery'
import { clearLastProjectId } from '../../../shared/lib/lastProject'

import { RemoveMemberDialog } from './RemoveMemberDialog'

export const ONLY_MANAGER_REASON = 'Only Manager. Make someone else a Manager first.'

/**
 * "Leave project" (f12 R8: any member may remove themselves). Disabled for the
 * last Manager with the reason shown next to it (R10) instead of a surprise
 * `Project.Members.LastManager` after the click; the server code is still
 * handled by the dialog. After leaving, the project is forgotten here and the
 * user lands on the Projects page.
 */
export function LeaveProjectControl() {
  const current = useCurrentProject()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const { userId } = useAuthSession()
  const membersQuery = useProjectMembersQuery(current?.projectId ?? 0)
  const [open, setOpen] = useState(false)

  if (current === null || userId === null) {
    return null
  }

  const members = membersQuery.data ?? []
  const managerCount = members.filter((member) => member.role === 'Manager').length
  const isLastManager = current.project.myRole === 'Manager' && managerCount <= 1 && membersQuery.isSuccess
  const me = members.find((member) => member.userId === userId)

  return (
    <>
      <div className="flex flex-col items-end gap-[var(--space-1)]">
        <Button type="button" disabled={isLastManager || !membersQuery.isSuccess} onClick={() => setOpen(true)}>
          Leave project
        </Button>
        {isLastManager && <p className="m-0 max-w-[260px] text-right text-[length:var(--font-size-xs)] text-text-muted">{ONLY_MANAGER_REASON}</p>}
      </div>

      {open && (
        <RemoveMemberDialog
          projectId={current.projectId}
          projectName={current.project.name}
          version={current.project.version}
          member={{ userId, label: me?.displayName ?? me?.userName ?? 'You' }}
          isSelf
          onClose={() => setOpen(false)}
          onRemoved={() => {
            clearLastProjectId(userId)
            queryClient.removeQueries({ queryKey: projectQueryKey(current.projectId) })
            navigate('/projects', { replace: true })
          }}
        />
      )}
    </>
  )
}
