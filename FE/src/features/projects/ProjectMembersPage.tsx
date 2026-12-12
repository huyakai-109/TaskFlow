import clsx from 'clsx'
import { useState } from 'react'

import { ApiError } from '../../api/client'
import { describeError, describeErrorCode } from '../../api/errorMessages'
import type { ProjectMember, ProjectRole } from '../../api/types'
import { Avatar } from '../../shared/components/Avatar'
import { Button } from '../../shared/components/Button'
import { MoveToast } from '../../shared/components/MoveToast'
import { RoleChip } from '../../shared/components/RoleChip'
import { useAuthSession } from '../../shared/hooks/useAuthSession'
import { useCurrentProject, useProjectPermission } from '../../shared/hooks/useCurrentProject'
import { useProjectMembersQuery } from '../../shared/hooks/useProjectMembersQuery'
import { userLabel } from '../../shared/lib/userLabel'

import { AddMemberDialog } from './components/AddMemberDialog'
import { ONLY_MANAGER_REASON } from './components/LeaveProjectControl'
import { RemoveMemberDialog } from './components/RemoveMemberDialog'
import { useChangeMemberRoleMutation } from './hooks/useProjectMutations'

const ROLES: ProjectRole[] = ['Member', 'Manager']

function StatusChip({ isActive }: { isActive: boolean }) {
  return (
    <span
      className={clsx(
        'inline-flex items-center rounded-pill px-[10px] text-[length:var(--font-size-xs)] leading-5 font-semibold',
        isActive ? 'bg-success-surface text-success' : 'bg-danger-surface text-danger',
      )}
    >
      {isActive ? 'Active' : 'Inactive'}
    </span>
  )
}

function MemberIdentity({ member, isSelf }: { member: ProjectMember; isSelf: boolean }) {
  return (
    <span className="flex min-w-0 items-center gap-[10px]">
      <Avatar userId={member.userId} name={userLabel(member)} avatarUrl={member.avatarUrl} size={28} />
      <span className="flex min-w-0 flex-col">
        <span className={clsx('truncate font-semibold', member.isActive ? 'text-text' : 'text-text-muted')}>
          {userLabel(member)}
          {isSelf && <span className="font-normal text-text-muted"> (you)</span>}
        </span>
        <span className="text-[length:var(--font-size-xs)] leading-4 text-text-muted">@{member.userName}</span>
      </span>
    </span>
  )
}

/**
 * Project settings > Members (f12 §11; approved mock sections 4 to 7 and 10).
 * A project Manager gets an inline role dropdown per row, "Add member", and
 * Remove (which opens the confirmation with what happens to that person's
 * work). The only Manager's dropdown and Remove are disabled with the reason on
 * the row (R10), and the server code is still handled. A project Member sees
 * the read-only list. An inactive account keeps its row with an "Inactive"
 * tag. Below 601px each table row is a card.
 */
export function ProjectMembersPage() {
  const current = useCurrentProject()
  const canManage = useProjectPermission('ManageProjectMembers')
  const { userId } = useAuthSession()
  const membersQuery = useProjectMembersQuery(current?.projectId ?? 0)
  const changeRole = useChangeMemberRoleMutation(current?.projectId ?? 0)
  const [addOpen, setAddOpen] = useState(false)
  const [removing, setRemoving] = useState<ProjectMember | null>(null)
  const [pendingUserId, setPendingUserId] = useState<number | null>(null)
  const [toastMessage, setToastMessage] = useState<string | null>(null)

  if (current === null) {
    return null
  }

  const { project, projectId } = current
  const members = membersQuery.data ?? []
  const managerCount = members.filter((member) => member.role === 'Manager').length

  function handleRoleChange(member: ProjectMember, role: ProjectRole) {
    setPendingUserId(member.userId)
    changeRole.mutate(
      { userId: member.userId, role, version: project.version },
      {
        onSettled: () => setPendingUserId(null),
        onError: (error) => setToastMessage(error instanceof ApiError ? describeErrorCode(error.errorCode) : describeError(error)),
      },
    )
  }

  return (
    <div className="flex flex-col gap-[var(--space-3)]">
      {canManage && (
        <div className="flex flex-wrap items-center justify-between gap-[var(--space-3)]">
          <p className="m-0 text-[length:var(--font-size-sm)] text-text-muted">Managers plan work and manage members. Members work on tasks.</p>
          <Button type="button" variant="primary" className="max-[600px]:min-h-11 max-[600px]:w-full" onClick={() => setAddOpen(true)}>
            Add member
          </Button>
        </div>
      )}

      {membersQuery.isPending && (
        <p role="status" className="text-[length:var(--font-size-sm)] text-text-muted">
          Loading members…
        </p>
      )}

      {membersQuery.isError && (
        <div role="alert" className="flex flex-col items-start gap-[var(--space-3)] rounded-md border border-danger-border bg-danger-surface p-[var(--space-4)] text-danger">
          <p className="m-0">{describeError(membersQuery.error)}</p>
          <Button type="button" size="sm" onClick={() => membersQuery.refetch()}>
            Try again
          </Button>
        </div>
      )}

      {membersQuery.isSuccess && members.length === 1 && members[0].userId === userId && (
        <div className="rounded-xl border border-dashed border-dashed-border px-[var(--space-4)] py-[var(--space-5)] text-center text-text-muted">
          <p className="m-0 mb-[var(--space-1)] text-[length:var(--font-size-lg)] font-semibold text-text">It&rsquo;s just you here</p>
          <p className="m-0">{canManage ? 'Add teammates so you can assign and review work together.' : 'A project Manager can add teammates.'}</p>
          {canManage && (
            <Button type="button" variant="primary" className="mt-[var(--space-3)]" onClick={() => setAddOpen(true)}>
              Add member
            </Button>
          )}
        </div>
      )}

      {membersQuery.isSuccess && members.length > 0 && !canManage && (
        <ul className="m-0 list-none p-0" aria-label="Project members">
          {members.map((member) => (
            <li key={member.userId} className="flex min-h-11 items-center gap-[10px] border-b border-border py-[10px]">
              <div className="min-w-0 flex-1">
                <MemberIdentity member={member} isSelf={member.userId === userId} />
              </div>
              {!member.isActive && <StatusChip isActive={false} />}
              <RoleChip role={member.role} />
            </li>
          ))}
        </ul>
      )}

      {membersQuery.isSuccess && members.length > 0 && canManage && (
        <table className="w-full table-fixed border-collapse text-[length:var(--font-size-base)] max-[600px]:block">
          <thead className="max-[600px]:sr-only">
            <tr className="border-b border-border text-left text-text-muted">
              <th className="w-[36%] py-[var(--space-2)] pr-[var(--space-2)] font-medium">Member</th>
              <th className="w-[26%] py-[var(--space-2)] pr-[var(--space-2)] font-medium">Role</th>
              <th className="w-[16%] py-[var(--space-2)] pr-[var(--space-2)] font-medium">Status</th>
              <th className="w-[22%] py-[var(--space-2)] font-medium">Actions</th>
            </tr>
          </thead>
          <tbody className="max-[600px]:flex max-[600px]:flex-col max-[600px]:gap-[var(--space-2)]">
            {members.map((member) => {
              const isSelf = member.userId === userId
              const isOnlyManager = member.role === 'Manager' && managerCount <= 1
              const isRowPending = pendingUserId === member.userId
              const hintId = `member-hint-${member.userId}`

              return (
                <tr
                  key={member.userId}
                  className="border-b border-border align-top max-[600px]:flex max-[600px]:flex-wrap max-[600px]:items-center max-[600px]:gap-[var(--space-2)] max-[600px]:rounded-xl max-[600px]:border max-[600px]:bg-surface max-[600px]:p-[var(--space-3)]"
                >
                  <td className="py-[11px] pr-[var(--space-2)] max-[600px]:min-w-0 max-[600px]:flex-1 max-[600px]:p-0">
                    <MemberIdentity member={member} isSelf={isSelf} />
                  </td>
                  <td className="py-[11px] pr-[var(--space-2)] max-[600px]:order-3 max-[600px]:flex-1 max-[600px]:p-0">
                    <select
                      aria-label={`Role for ${userLabel(member)}`}
                      aria-describedby={isOnlyManager ? hintId : undefined}
                      className="min-h-9 w-full max-w-[130px] rounded-md border border-border bg-bg px-[var(--space-2)] text-text [font:inherit] disabled:opacity-55 max-[600px]:min-h-10 max-[600px]:max-w-none"
                      value={member.role}
                      disabled={isOnlyManager || isRowPending}
                      onChange={(event) => handleRoleChange(member, event.target.value as ProjectRole)}
                    >
                      {ROLES.map((role) => (
                        <option key={role} value={role}>
                          {role}
                        </option>
                      ))}
                    </select>
                    {isOnlyManager && (
                      <p id={hintId} className="m-0 mt-[4px] text-[length:var(--font-size-xs)] leading-4 text-text-muted">
                        {ONLY_MANAGER_REASON}
                      </p>
                    )}
                  </td>
                  <td className="py-[11px] pr-[var(--space-2)] max-[600px]:order-2 max-[600px]:p-0">
                    <StatusChip isActive={member.isActive} />
                  </td>
                  <td className="py-[11px] max-[600px]:order-4 max-[600px]:p-0">
                    <Button
                      type="button"
                      size="sm"
                      className="max-[600px]:min-h-10"
                      disabled={isOnlyManager || isRowPending}
                      aria-label={`Remove ${userLabel(member)}`}
                      onClick={() => setRemoving(member)}
                    >
                      Remove
                    </Button>
                  </td>
                </tr>
              )
            })}
          </tbody>
        </table>
      )}

      {addOpen && (
        <AddMemberDialog
          projectId={projectId}
          version={project.version}
          onClose={() => setAddOpen(false)}
          onAdded={(member) => {
            setAddOpen(false)
            setToastMessage(`Added ${userLabel(member)} to ${project.name}.`)
          }}
        />
      )}

      {removing !== null && (
        <RemoveMemberDialog
          projectId={projectId}
          projectName={project.name}
          version={project.version}
          member={{ userId: removing.userId, label: userLabel(removing) }}
          isSelf={removing.userId === userId}
          onClose={() => setRemoving(null)}
          onRemoved={() => {
            setToastMessage(`Removed ${userLabel(removing)} from ${project.name}.`)
            setRemoving(null)
          }}
        />
      )}

      {toastMessage !== null && <MoveToast message={toastMessage} onDismiss={() => setToastMessage(null)} />}
    </div>
  )
}
