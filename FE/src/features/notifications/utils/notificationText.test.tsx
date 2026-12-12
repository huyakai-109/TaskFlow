import { describe, expect, it } from 'vitest'

import type { TaskNotification } from '../../../api/types'

import { notificationText } from './notificationText'

function notification(overrides: Partial<TaskNotification> = {}): TaskNotification {
  return {
    id: 1,
    taskId: 10,
    projectId: 1,
    projectName: 'Website Redesign',
    event: 'ReturnedForRework',
    isRead: false,
    readAt: null,
    createdAt: new Date().toISOString(),
    task: { id: 10, title: 'Fix the widget' },
    actor: { id: 2, userName: 'member2' },
    reason: null,
    ...overrides,
  }
}

/** AC50 — every event's text, plus unknown, from the extracted utils module (A1). */
describe('notificationText (f11 SPEC §12.4, A1)', () => {
  it('renders ReturnedForRework with the actor', () => {
    expect(notificationText(notification({ event: 'ReturnedForRework' }), 'Lan')).toBe(
      '"Fix the widget" was sent back for rework by Lan',
    )
  })

  it('renders Assigned', () => {
    expect(notificationText(notification({ event: 'Assigned' }), 'Lan')).toBe('Lan assigned you "Fix the widget"')
  })

  it('renders Reopened', () => {
    expect(notificationText(notification({ event: 'Reopened' }), 'Lan')).toBe('Lan reopened "Fix the widget"')
  })

  it('renders ReviewTaken', () => {
    expect(notificationText(notification({ event: 'ReviewTaken' }), 'Lan')).toBe('Lan is reviewing "Fix the widget"')
  })

  it('renders ReviewCompleted verbatim (AC50)', () => {
    expect(notificationText(notification({ event: 'ReviewCompleted', task: { id: 10, title: 'Fix the widget' } }), 'Lan')).toBe(
      'Lan finished reviewing "Fix the widget" — you can mark it Done',
    )
  })

  it('falls back to generic copy for an event this client does not recognise yet', () => {
    expect(notificationText(notification({ event: 'SomethingNew' as TaskNotification['event'] }), 'Lan')).toBe(
      '"Fix the widget" was updated',
    )
  })

  it('falls back to "Someone" for a legacy/system row with no actor (F06 AC8 / f11 AC22)', () => {
    expect(notificationText(notification({ event: 'Assigned' }), null)).toBe('Someone assigned you "Fix the widget"')
  })
})
