import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'

import type { TaskNotification } from '../../../api/types'

import { NotificationBell, notificationText } from './NotificationBell'

const {
  useNotificationsQuery,
  useUnreadNotificationCountQuery,
  useUsersQuery,
  useHasPermission,
  useReviewQueueQuery,
  useMarkNotificationReadMutation,
  useMarkAllNotificationsReadMutation,
} = vi.hoisted(() => ({
  useNotificationsQuery: vi.fn(),
  useUnreadNotificationCountQuery: vi.fn(),
  useUsersQuery: vi.fn(),
  useHasPermission: vi.fn(),
  useReviewQueueQuery: vi.fn(),
  useMarkNotificationReadMutation: vi.fn(),
  useMarkAllNotificationsReadMutation: vi.fn(),
}))

vi.mock('../hooks/useNotificationsQuery', () => ({ useNotificationsQuery }))
vi.mock('../hooks/useUnreadNotificationCountQuery', () => ({ useUnreadNotificationCountQuery }))
vi.mock('../../../shared/hooks/useUsersQuery', () => ({ useUsersQuery }))
vi.mock('../../../shared/hooks/useHasPermission', () => ({ useHasPermission }))
vi.mock('../../../shared/hooks/useReviewQueueQuery', () => ({ useReviewQueueQuery }))
vi.mock('../hooks/useMarkNotificationReadMutation', () => ({ useMarkNotificationReadMutation }))
vi.mock('../hooks/useMarkAllNotificationsReadMutation', () => ({ useMarkAllNotificationsReadMutation }))

function notification(overrides: Partial<TaskNotification> = {}): TaskNotification {
  return {
    id: 1,
    taskId: 10,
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

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
})

describe('notificationText (f11 SPEC §12.4)', () => {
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

  it('falls back to generic copy for an event this client does not recognise yet', () => {
    expect(notificationText(notification({ event: 'SomethingNew' as TaskNotification['event'] }), 'Lan')).toBe(
      '"Fix the widget" was updated',
    )
  })

  it('falls back to "Someone" for a legacy/system row with no actor (F06 AC8 / f11 AC22)', () => {
    expect(notificationText(notification({ event: 'Assigned' }), null)).toBe('Someone assigned you "Fix the widget"')
  })
})

function renderBell() {
  render(
    <MemoryRouter>
      <NotificationBell />
    </MemoryRouter>,
  )
}

describe('NotificationBell — pinned review-queue row (f11 SPEC §12.4)', () => {
  function setUpCommonMocks() {
    useUsersQuery.mockReturnValue({ data: [] })
    useMarkNotificationReadMutation.mockReturnValue({ mutate: vi.fn(), isPending: false })
    useMarkAllNotificationsReadMutation.mockReturnValue({ mutate: vi.fn(), isPending: false })
    useNotificationsQuery.mockReturnValue({
      data: { pages: [] },
      isPending: false,
      isError: false,
      hasNextPage: false,
      isFetchingNextPage: false,
      isFetchNextPageError: false,
      fetchNextPage: vi.fn(),
    })
    useUnreadNotificationCountQuery.mockReturnValue({ data: 0 })
  }

  it('shows the pinned row and "No other notifications." when the caller can review and the queue is non-empty', () => {
    setUpCommonMocks()
    useHasPermission.mockReturnValue(true)
    useReviewQueueQuery.mockReturnValue({ data: { pagination: { totalItems: 3 } } })

    renderBell()
    fireEvent.click(screen.getByRole('button', { name: 'Notifications' }))

    expect(screen.getByRole('link', { name: /3 tasks waiting for review/ })).not.toBeNull()
    expect(screen.getByText('No other notifications.')).not.toBeNull()
    // Never counted in the badge (R15) — the badge comes from `useUnreadNotificationCountQuery` alone (0 here).
    expect(screen.queryByText('3')).toBeNull()
  })

  it('hides the pinned row for a caller without ReviewTasks, even with a queue count', () => {
    setUpCommonMocks()
    useHasPermission.mockReturnValue(false)
    useReviewQueueQuery.mockReturnValue({ data: undefined })

    renderBell()
    fireEvent.click(screen.getByRole('button', { name: 'Notifications' }))

    expect(screen.queryByText(/waiting for review/)).toBeNull()
    expect(screen.getByText('You’re all caught up.')).not.toBeNull()
  })

  it('hides the pinned row when the queue is empty, even with ReviewTasks', () => {
    setUpCommonMocks()
    useHasPermission.mockReturnValue(true)
    useReviewQueueQuery.mockReturnValue({ data: { pagination: { totalItems: 0 } } })

    renderBell()
    fireEvent.click(screen.getByRole('button', { name: 'Notifications' }))

    expect(screen.queryByText(/waiting for review/)).toBeNull()
    expect(screen.getByText('You’re all caught up.')).not.toBeNull()
  })
})
