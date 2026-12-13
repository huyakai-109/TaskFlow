import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { NotificationBell } from './NotificationBell'

const {
  useNotificationsQuery,
  useUnreadNotificationCountQuery,
  useUsersQuery,
  useIsAdmin,
  useReviewQueueQuery,
  useMarkNotificationReadMutation,
  useMarkAllNotificationsReadMutation,
} = vi.hoisted(() => ({
  useNotificationsQuery: vi.fn(),
  useUnreadNotificationCountQuery: vi.fn(),
  useUsersQuery: vi.fn(),
  useIsAdmin: vi.fn(),
  useReviewQueueQuery: vi.fn(),
  useMarkNotificationReadMutation: vi.fn(),
  useMarkAllNotificationsReadMutation: vi.fn(),
}))

vi.mock('../hooks/useNotificationsQuery', () => ({ useNotificationsQuery }))
vi.mock('../hooks/useUnreadNotificationCountQuery', () => ({ useUnreadNotificationCountQuery }))
vi.mock('../../../shared/hooks/useUsersQuery', () => ({ useUsersQuery }))
vi.mock('../../../shared/hooks/useIsAdmin', () => ({ useIsAdmin }))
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
    useIsAdmin.mockReturnValue(false)
    useReviewQueueQuery.mockReturnValue({ data: { pagination: { totalItems: 3 } } })

    renderBell()
    fireEvent.click(screen.getByRole('button', { name: 'Notifications' }))

    expect(screen.getByRole('link', { name: /3 tasks waiting for review/ })).not.toBeNull()
    expect(screen.getByText('No other notifications.')).not.toBeNull()
    // Never counted in the badge (R15) — the badge comes from `useUnreadNotificationCountQuery` alone (0 here).
    expect(screen.queryByText('3')).toBeNull()
  })

  it('hides the pinned row for the Admin (no tasks at all), even with a queue count', () => {
    setUpCommonMocks()
    useIsAdmin.mockReturnValue(true)
    useReviewQueueQuery.mockReturnValue({ data: undefined })

    renderBell()
    fireEvent.click(screen.getByRole('button', { name: 'Notifications' }))

    expect(screen.queryByText(/waiting for review/)).toBeNull()
    expect(screen.getByText('You’re all caught up.')).not.toBeNull()
  })

  it('hides the pinned row when the queue is empty', () => {
    setUpCommonMocks()
    useIsAdmin.mockReturnValue(false)
    useReviewQueueQuery.mockReturnValue({ data: { pagination: { totalItems: 0 } } })

    renderBell()
    fireEvent.click(screen.getByRole('button', { name: 'Notifications' }))

    expect(screen.queryByText(/waiting for review/)).toBeNull()
    expect(screen.getByText('You’re all caught up.')).not.toBeNull()
  })
})

describe('NotificationBell — project chip (f12, approved mock section 8)', () => {
  it('shows one neutral chip with the project name on each row, linking to that project\'s board', () => {
    useUsersQuery.mockReturnValue({ data: [] })
    useIsAdmin.mockReturnValue(false)
    useReviewQueueQuery.mockReturnValue({ data: undefined })
    useMarkNotificationReadMutation.mockReturnValue({ mutate: vi.fn(), isPending: false })
    useMarkAllNotificationsReadMutation.mockReturnValue({ mutate: vi.fn(), isPending: false })
    useUnreadNotificationCountQuery.mockReturnValue({ data: 1 })
    useNotificationsQuery.mockReturnValue({
      data: {
        pages: [
          {
            result: [
              {
                id: 9,
                taskId: 23,
                projectId: 7,
                projectName: 'Website Redesign',
                event: 'Assigned',
                isRead: false,
                readAt: null,
                createdAt: new Date().toISOString(),
                task: { id: 23, title: 'Homepage hero' },
                actor: null,
                reason: null,
              },
            ],
            pagination: null,
          },
        ],
      },
      isPending: false,
      isError: false,
      hasNextPage: false,
      isFetchingNextPage: false,
      isFetchNextPageError: false,
      fetchNextPage: vi.fn(),
    })

    renderBell()
    fireEvent.click(screen.getByRole('button', { name: /^Notifications/ }))

    const chip = screen.getByRole('link', { name: 'Website Redesign' })
    expect(chip.getAttribute('href')).toBe('/projects/7/board')
  })
})
