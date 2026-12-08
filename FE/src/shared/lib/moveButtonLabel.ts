import type { AllowedTransition, TaskStatus } from '../../api/types'
import { STATUS_LABELS } from './statusLabels'

/**
 * The two transition labels SPEC.md names explicitly — "Submit for review"
 * (Task detail §5.3) and "Start" (My tasks §5.8, the "Up next" card) — both
 * only for the one single-move case they're drawn for. Every other
 * transition keeps the plain "Move to X" rather than inventing unasked-for
 * copy (second use, pulled out of `WorkflowStrip.tsx`).
 */
export function moveButtonLabel(status: TaskStatus, move: AllowedTransition): string {
  // Revision R2 (D11 "requiresTakeover"): an unassigned Todo task offers
  // `InProgress` to anyone with `AssignTasks`, but clicking it must read as
  // "take it and start", not a bare "Start" — this caller is not yet the
  // assignee and the move will chain an assign first (`useAssignAndMoveTaskMutation`).
  if (move.requiresTakeover) {
    return 'Take it and start'
  }

  if (status === 'InProgress' && move.status === 'Review') {
    return 'Submit for review'
  }

  if (status === 'Todo' && move.status === 'InProgress') {
    return 'Start'
  }

  // A1 (docs/design/SPEC.md §12.1 "Move labels") — the old "Approve"/"Send
  // back"/"Move to Done" labels for these two edges are retired.
  if (status === 'Review' && move.status === 'Done') {
    return 'Mark Done'
  }

  if (status === 'Review' && move.status === 'InProgress') {
    return 'Send back for rework'
  }

  return `Move to ${STATUS_LABELS[move.status]}`
}
