import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'

import { describeError, describeErrorCode, describeMarkDoneRefusal } from '../../api/errorMessages'
import type { TaskPriority, TaskStatus } from '../../api/types'
import { AssignAndMoveDialog } from '../../shared/components/AssignAndMoveDialog'
import { Button } from '../../shared/components/Button'
import { MoveRefusalDialog } from '../../shared/components/MoveRefusalDialog'
import { MoveToast } from '../../shared/components/MoveToast'
import { PresenceStack } from '../../shared/components/PresenceStack'
import { useAssignAndMoveTaskMutation } from '../../shared/hooks/useAssignAndMoveTaskMutation'
import { useAssignTaskMutation } from '../../shared/hooks/useAssignTaskMutation'
import { useAuthSession } from '../../shared/hooks/useAuthSession'
import { useBoardQuery } from '../../shared/hooks/useBoardQuery'
import { useFinishReviewMutation } from '../../shared/hooks/useFinishReviewMutation'
import { useMoveTaskMutation } from '../../shared/hooks/useMoveTaskMutation'
import { useStepOffReviewMutation } from '../../shared/hooks/useStepOffReviewMutation'
import { useTakeReviewMutation } from '../../shared/hooks/useTakeReviewMutation'
import { useUsersQuery } from '../../shared/hooks/useUsersQuery'
import { isTypingTarget } from '../../shared/lib/isTypingTarget'
import { STATUS_LABELS } from '../../shared/lib/statusLabels'
import { getTaskActionView } from '../../shared/lib/taskActions'
import { userLabel } from '../../shared/lib/userLabel'

import { AssigneePickerDialog } from './components/AssigneePickerDialog'
import { EditTaskDialog } from './components/EditTaskDialog'
import { HistoryTimeline } from './components/HistoryTimeline'
import { PropertiesPanel } from './components/PropertiesPanel'
import { ReopenDialog } from './components/ReopenDialog'
import { StepOffReviewDialog } from './components/StepOffReviewDialog'
import { TimeLogPanel } from './components/TimeLogPanel'
import { WorkflowStrip } from './components/WorkflowStrip'
import { useReopenTaskMutation } from './hooks/useReopenTaskMutation'
import { useTaskHistoryQuery } from './hooks/useTaskHistoryQuery'
import { useTaskQuery } from './hooks/useTaskQuery'
import { useUpdateDueDateMutation } from './hooks/useUpdateDueDateMutation'
import { useUpdatePriorityMutation } from './hooks/useUpdatePriorityMutation'

const noteClass = 'text-[length:var(--font-size-sm)] text-text-muted'
const errorBoxClass =
  'flex flex-col items-start gap-[var(--space-3)] rounded-md border border-danger-border bg-danger-surface p-[var(--space-4)] text-danger'

const CONFLICT_CODES = new Set(['Task.Move.Conflict', 'Task.Move.NotFound'])

/** `Conflict`/`NotFound` codes across the properties-panel operations get a toast, same as a drag refusal; anything else is a field-level message. */
function isConflictLike(code: string | null): boolean {
  return code !== null && (code.endsWith('.Conflict') || code.endsWith('.NotFound'))
}

/**
 * The task detail screen (`docs/design/SPEC.md` §5.3 and `docs/design/png/TaskDetail.png`): workflow
 * strip with every legal move plus the Manager/Admin-only reopen action,
 * read-only activity timeline (F04), and the properties panel. Routed at
 * `/tasks/:id`, reachable from a board card's key or title (`TaskCard`).
 */
export function TaskDetailPage() {
  const { id } = useParams<{ id: string }>()
  const navigate = useNavigate()
  const taskId = Number(id)
  const taskQuery = useTaskQuery(taskId)
  const historyQuery = useTaskHistoryQuery(taskId)
  const usersQuery = useUsersQuery()
  const { userId } = useAuthSession()
  // `J`/`K` previous/next task, `⌘↵` primary action (`docs/design/SPEC.md`
  // §5.3/§6 point 7, built 2026-11-11). Board data, already cached by
  // `useBoardQuery` elsewhere in the app (same `['board']` query key), gives
  // the ordered list of same-status tasks to step through; a cold visit
  // directly to `/tasks/:id` fetches it fresh.
  const boardQuery = useBoardQuery()

  const [refusal, setRefusal] = useState<{ code: string | null; taskTitle: string; message: string | null } | null>(
    null,
  )
  const [toastMessage, setToastMessage] = useState<string | null>(null)
  const [reopenOpen, setReopenOpen] = useState(false)
  const [stepOffReviewOpen, setStepOffReviewOpen] = useState(false)
  const [stepOffReviewErrorMessage, setStepOffReviewErrorMessage] = useState<string | null>(null)
  const [editOpen, setEditOpen] = useState(false)
  const [assigneePickerOpen, setAssigneePickerOpen] = useState(false)
  const [priorityError, setPriorityError] = useState<string | null>(null)
  const [dueDateError, setDueDateError] = useState<string | null>(null)
  const [assignErrorCode, setAssignErrorCode] = useState<string | null>(null)
  const [assignErrorMessage, setAssignErrorMessage] = useState<string | null>(null)
  const [assignAndMove, setAssignAndMove] = useState<{ toStatus: TaskStatus; version: string } | null>(null)
  const [assignAndMoveErrorCode, setAssignAndMoveErrorCode] = useState<string | null>(null)
  const [assignAndMoveErrorMessage, setAssignAndMoveErrorMessage] = useState<string | null>(null)

  const moveMutation = useMoveTaskMutation({
    onRefused: (code, variables, message) => {
      if (code !== null && CONFLICT_CODES.has(code)) {
        setToastMessage(describeErrorCode(code, message))
        return
      }

      if (code === 'Task.Move.AssigneeRequired') {
        setAssignAndMoveErrorCode(null)
        setAssignAndMoveErrorMessage(null)
        setAssignAndMove({ toStatus: variables.toStatus, version: variables.version })
        return
      }

      // A1 (docs/design/SPEC.md §12.1 "Review codes") — the Review→Done
      // `ActorNotAssignee` refusal gets its own copy naming the holder,
      // chosen here rather than the generic map entry; every other move's
      // `ActorNotAssignee` keeps the dialog below with its generic text.
      if (code === 'Task.Move.ActorNotAssignee' && variables.toStatus === 'Done' && taskQuery.data?.status === 'Review') {
        const current = taskQuery.data
        const holderRoster = current.assignee === null ? null : (usersQuery.data?.find((user) => user.id === current.assignee!.id) ?? null)
        setToastMessage(describeMarkDoneRefusal(current.assignee === null ? null : userLabel(holderRoster ?? current.assignee)))
        return
      }

      setRefusal({ code, taskTitle: variables.taskTitle, message })
    },
  })

  const assignAndMoveMutation = useAssignAndMoveTaskMutation({
    onRefused: (failure) => {
      if (failure.step === 'move') {
        setAssignAndMove(null)
        setToastMessage(describeErrorCode(failure.code, failure.message))
        return
      }

      setAssignAndMoveErrorCode(failure.code)
      setAssignAndMoveErrorMessage(failure.message)
    },
  })

  const reopenMutation = useReopenTaskMutation({
    onRefused: (code) => setToastMessage(describeErrorCode(code)),
  })

  const takeReviewMutation = useTakeReviewMutation({
    onRefused: (code) => setToastMessage(describeErrorCode(code)),
  })

  const finishReviewMutation = useFinishReviewMutation({
    onRefused: (code) => setToastMessage(describeErrorCode(code)),
  })

  const stepOffReviewMutation = useStepOffReviewMutation({
    onRefused: (code, message) => {
      if (code === 'Task.StepOffReview.ReasonRequired') {
        setStepOffReviewErrorMessage(describeErrorCode(code))
        return
      }

      setStepOffReviewOpen(false)
      setToastMessage(describeErrorCode(code, message))
    },
  })

  const priorityMutation = useUpdatePriorityMutation({
    onRefused: (code) => {
      if (isConflictLike(code)) {
        setToastMessage(describeErrorCode(code))
        return
      }

      setPriorityError(describeErrorCode(code))
    },
  })

  const dueDateMutation = useUpdateDueDateMutation({
    onRefused: (code) => {
      if (isConflictLike(code)) {
        setToastMessage(describeErrorCode(code))
        return
      }

      setDueDateError(describeErrorCode(code))
    },
  })

  const assignMutation = useAssignTaskMutation({
    onRefused: (code, message) => {
      if (isConflictLike(code)) {
        setToastMessage(describeErrorCode(code, message))
        setAssigneePickerOpen(false)
        return
      }

      // "Take over" (`WorkflowStrip`/`CardMoveAction`) shares this mutation
      // with the picker but has no dialog of its own to show a field error
      // in — a toast either way, same as every other non-dialog refusal on
      // this page. The picker's own inline error only applies while it's open.
      if (assigneePickerOpen) {
        setAssignErrorCode(code)
        setAssignErrorMessage(message)
        return
      }

      setToastMessage(describeErrorCode(code, message))
    },
  })

  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      const task = taskQuery.data

      if (task === undefined || isTypingTarget(event.target)) {
        return
      }

      if ((event.metaKey || event.ctrlKey) && event.key === 'Enter') {
        // A1 one-primary rule (`WorkflowStrip`, SPEC §12): Take review >
        // Finish review > the forward move (Mark Done included — it's just
        // the forward move out of Review). Review→InProgress (send back) is
        // the one backward move and is never bound to `⌘↵`.
        if (task.canTakeReview) {
          event.preventDefault()
          takeReviewMutation.mutate({ taskId: task.id, version: task.version })
          return
        }

        if (task.canFinishReview) {
          event.preventDefault()
          finishReviewMutation.mutate({ taskId: task.id, version: task.version })
          return
        }

        const forwardMove = task.allowedTransitions.find(
          (t) => t.operation === 'Move' && !(task.status === 'Review' && t.status === 'InProgress'),
        )

        if (forwardMove !== undefined) {
          event.preventDefault()
          moveMutation.mutate({ taskId: task.id, toStatus: forwardMove.status, version: task.version, taskTitle: task.title })
        }

        return
      }

      const key = event.key.toLowerCase()

      if ((key !== 'j' && key !== 'k') || event.metaKey || event.ctrlKey || event.altKey) {
        return
      }

      const items = boardQuery.data?.columns.find((c) => c.status === task.status)?.items ?? []
      const index = items.findIndex((item) => item.id === task.id)

      if (index === -1) {
        return
      }

      const target = items[key === 'j' ? index + 1 : index - 1]

      if (target !== undefined) {
        navigate(`/tasks/${target.id}`)
      }
    }

    document.addEventListener('keydown', onKeyDown)
    return () => document.removeEventListener('keydown', onKeyDown)
  }, [taskQuery.data, boardQuery.data, moveMutation, takeReviewMutation, finishReviewMutation, navigate])

  if (taskQuery.isPending) {
    return (
      <p className={noteClass} role="status">
        Loading task…
      </p>
    )
  }

  if (taskQuery.isError) {
    return (
      <div className={errorBoxClass} role="alert">
        <p>{describeError(taskQuery.error)}</p>
        <Link to="/projects">Back to projects</Link>
      </div>
    )
  }

  const task = taskQuery.data
  const { moves, reopen, showTakeOver } = getTaskActionView(task)
  const reviewerRoster = task.reviewer === null ? null : (usersQuery.data?.find((user) => user.id === task.reviewer!.id) ?? null)
  const reviewerName = task.reviewer === null ? null : userLabel(reviewerRoster ?? task.reviewer)
  const isCallerReviewer = task.reviewer !== null && task.reviewer.id === userId
  const isCallerHolder = task.assignee !== null && task.assignee.id === userId
  const holderRoster = task.assignee === null ? null : (usersQuery.data?.find((user) => user.id === task.assignee!.id) ?? null)
  const holderName = task.assignee === null ? null : userLabel(holderRoster ?? task.assignee)

  function handlePriorityChange(priority: TaskPriority) {
    setPriorityError(null)
    priorityMutation.mutate({ taskId: task.id, priority, version: task.version })
  }

  function handleDueDateChange(dueDate: string | null) {
    setDueDateError(null)
    dueDateMutation.mutate({ taskId: task.id, dueDate, version: task.version })
  }

  function handleAssign(assigneeId: number | null) {
    setAssignErrorCode(null)
    setAssignErrorMessage(null)
    assignMutation.mutate(
      { taskId: task.id, assigneeId, version: task.version },
      { onSuccess: () => setAssigneePickerOpen(false) },
    )
  }

  return (
    // No hard `max-w` beyond the shared ultra-wide cap (layout fix,
    // 2026-11-12 again) — `main` below already has a large flex-grow factor
    // and only needed its own `max-w-[800px]` removed to actually use it.
    <section className="mx-auto flex w-full max-w-[1680px] flex-col gap-[var(--space-5)]">
      <div className="flex flex-col gap-[var(--space-3)]">
        {/* The top bar's `Board / #id title` crumb is hidden below 1024px (the bar is full), so narrower screens get this link. */}
        <Link to={`/projects/${task.projectId}/board`} className="w-fit text-[length:var(--font-size-sm)] text-accent-ink min-[1024px]:hidden">
          Back to board
        </Link>
        <div className="flex flex-wrap items-center gap-[var(--space-3)]">
          <h1 className="m-0 text-[length:var(--font-size-display)] font-semibold tracking-[-0.02em]">{task.title}</h1>
          <Button type="button" size="sm" onClick={() => setEditOpen(true)}>
            Edit
          </Button>
          <span className="ml-auto flex items-center gap-[var(--space-3)]">
            <PresenceStack scope={`task:${task.id}`} label="Viewing" />
            <span className="flex items-center gap-[var(--space-1)] text-[length:var(--font-size-xs)] text-text-muted">
              <kbd className="rounded-[5px] bg-sidebar px-[6px] py-[1px] font-mono">J</kbd>
              <kbd className="rounded-[5px] bg-sidebar px-[6px] py-[1px] font-mono">K</kbd>
              next / previous task
            </span>
          </span>
        </div>
        {task.description !== null && task.description !== '' && (
          <p className="text-[length:var(--font-size-md)] text-text-muted [line-height:24px]">{task.description}</p>
        )}
      </div>

      <div className="flex flex-wrap items-start gap-[var(--space-5)]">
        <main className="flex min-w-[320px] flex-[999_1_540px] flex-col gap-[var(--space-5)]">
          <WorkflowStrip
            status={task.status}
            moves={moves}
            reopen={reopen}
            onMove={(toStatus) =>
              moveMutation.mutate({ taskId: task.id, toStatus, version: task.version, taskTitle: task.title })
            }
            onReopenRequested={() => setReopenOpen(true)}
            showTakeOver={showTakeOver}
            isTakeOverPending={assignMutation.isPending}
            onTakeOver={() => {
              if (userId !== null) {
                assignMutation.mutate({ taskId: task.id, assigneeId: userId, version: task.version })
              }
            }}
            canTakeReview={task.canTakeReview}
            isTakeReviewPending={takeReviewMutation.isPending}
            onTakeReview={() => takeReviewMutation.mutate({ taskId: task.id, version: task.version })}
            canFinishReview={task.canFinishReview}
            isFinishReviewPending={finishReviewMutation.isPending}
            onFinishReview={() => finishReviewMutation.mutate({ taskId: task.id, version: task.version })}
            canStepOffReview={task.canStepOffReview}
            isCallerReviewer={isCallerReviewer}
            isCallerHolder={isCallerHolder}
            isReviewFinished={task.reviewCompletedAt !== null}
            isStepOffReviewPending={stepOffReviewMutation.isPending}
            onStepOffReview={() => stepOffReviewMutation.mutate({ taskId: task.id, version: task.version })}
            onStepOffReviewRequested={() => {
              setStepOffReviewErrorMessage(null)
              setStepOffReviewOpen(true)
            }}
            reviewerName={reviewerName}
            holderName={holderName}
          />

          <TimeLogPanel taskId={task.id} taskCreatedAt={task.createdAt} onNotify={setToastMessage} />

          <section aria-labelledby="activity-heading" className="flex flex-col gap-[var(--space-4)]">
            <div className="flex flex-wrap items-center justify-between gap-[var(--space-2)]">
              <h2 id="activity-heading" className="text-[length:var(--font-size-lg)] font-semibold">
                Activity
              </h2>
              <span className="text-[length:var(--font-size-xs)] text-text-muted">
                Permanent — entries can&rsquo;t be edited or deleted
              </span>
            </div>
            {historyQuery.isPending && (
              <p role="status" className={noteClass}>
                Loading history…
              </p>
            )}
            {historyQuery.isError && (
              <p role="alert" className={noteClass}>
                {describeError(historyQuery.error)}
              </p>
            )}
            {historyQuery.isSuccess && <HistoryTimeline entries={historyQuery.data} />}
          </section>
        </main>

        <PropertiesPanel
          task={task}
          onEditPriority={handlePriorityChange}
          isPriorityPending={priorityMutation.isPending}
          priorityError={priorityError}
          onEditDueDate={handleDueDateChange}
          isDueDatePending={dueDateMutation.isPending}
          dueDateError={dueDateError}
          onOpenAssigneePicker={() => setAssigneePickerOpen(true)}
          isAssigneePending={assignMutation.isPending}
        />
      </div>

      {reopenOpen && (
        <ReopenDialog
          taskTitle={task.title}
          isPending={reopenMutation.isPending}
          onCancel={() => setReopenOpen(false)}
          onSubmit={(reason) => {
            reopenMutation.mutate(
              { taskId: task.id, reason, version: task.version },
              { onSuccess: () => setReopenOpen(false) },
            )
          }}
        />
      )}

      {stepOffReviewOpen && task.reviewer !== null && (
        <StepOffReviewDialog
          reviewerName={reviewerName ?? task.reviewer.userName}
          isFinished={task.reviewCompletedAt !== null}
          isPending={stepOffReviewMutation.isPending}
          errorMessage={stepOffReviewErrorMessage}
          onCancel={() => setStepOffReviewOpen(false)}
          onSubmit={(reason) => {
            stepOffReviewMutation.mutate(
              { taskId: task.id, version: task.version, reason },
              { onSuccess: () => setStepOffReviewOpen(false) },
            )
          }}
        />
      )}

      {editOpen && (
        <EditTaskDialog
          task={task}
          onClose={() => setEditOpen(false)}
          onRefused={(code) => {
            if (isConflictLike(code)) {
              setToastMessage(describeErrorCode(code))
              setEditOpen(false)
            }
          }}
        />
      )}

      {assigneePickerOpen && (
        <AssigneePickerDialog
          currentAssigneeId={task.assignee?.id ?? null}
          taskStatus={task.status}
          canAssignOthers={task.canAssignOthers}
          isPending={assignMutation.isPending}
          errorCode={assignErrorCode}
          errorMessage={assignErrorMessage}
          onClose={() => setAssigneePickerOpen(false)}
          onSelect={handleAssign}
        />
      )}

      {assignAndMove !== null && (
        <AssignAndMoveDialog
          taskTitle={task.title}
          toStatusLabel={STATUS_LABELS[assignAndMove.toStatus]}
          isPending={assignAndMoveMutation.isPending}
          errorCode={assignAndMoveErrorCode}
          errorMessage={assignAndMoveErrorMessage}
          onClose={() => setAssignAndMove(null)}
          onConfirm={() => {
            if (userId === null) {
              return
            }

            assignAndMoveMutation.mutate(
              { taskId: task.id, toStatus: assignAndMove.toStatus, assigneeId: userId, version: assignAndMove.version },
              { onSuccess: () => setAssignAndMove(null) },
            )
          }}
        />
      )}

      {refusal !== null && (
        <MoveRefusalDialog
          code={refusal.code}
          taskTitle={refusal.taskTitle}
          message={refusal.message}
          onClose={() => setRefusal(null)}
        />
      )}

      {toastMessage !== null && <MoveToast message={toastMessage} onDismiss={() => setToastMessage(null)} />}
    </section>
  )
}
