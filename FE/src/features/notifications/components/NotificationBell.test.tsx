import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { NotificationBell } from './NotificationBell'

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

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
})

// `notificationText` itself is tested in `../utils/notificationText.test.tsx`
// (A1 — moved out of this component file so a component file exports
// components only).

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
