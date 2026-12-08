import type { TaskNotification } from '../../../api/types'

/**
 * One row's text (f11 SPEC §12.4) — a `switch` on `event`, not the fixed
 * "sent back for rework" string every row used to get regardless of its own
 * event (contradiction 4, f11): the client used to mis-render every new
 * event type until Gate 1 shipped alongside the backend that produces them.
 * `actorName` is `null` for a legacy/system row (F06 AC8/f11 AC22).
 *
 * Moved out of `NotificationBell.tsx` (A1) — a component file exports
 * components only, which keeps Fast Refresh and oxlint's
 * `no-restricted-exports`/"only-export-components" rule clean (the warning
 * this used to trigger there is gone now that it lives in a plain utils
 * module, `frontend.md` §2 "second real use" not applying here since this
 * split is about the lint rule, not reuse).
 */
export function notificationText(notification: TaskNotification, actorName: string | null): string {
  const title = notification.task.title

  switch (notification.event) {
    case 'ReturnedForRework':
      return `"${title}" was sent back for rework${actorName !== null ? ` by ${actorName}` : ''}`
    case 'Assigned':
      return `${actorName ?? 'Someone'} assigned you "${title}"`
    case 'Reopened':
      return `${actorName ?? 'Someone'} reopened "${title}"`
    case 'ReviewTaken':
      return `${actorName ?? 'Someone'} is reviewing "${title}"`
    case 'ReviewCompleted':
      return `${actorName ?? 'Someone'} finished reviewing "${title}" — you can mark it Done`
    default:
      return `"${title}" was updated`
  }
}
