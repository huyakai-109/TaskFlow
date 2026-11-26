import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { ReviewerAvatar } from './ReviewerAvatar'

const { useAvatarUrl } = vi.hoisted(() => ({ useAvatarUrl: vi.fn() }))

vi.mock('../../../shared/hooks/useAvatarUrl', () => ({ useAvatarUrl }))

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
})

describe('ReviewerAvatar — board card reviewer indicator (avatar ring + badge, revised 2026-11-26)', () => {
  it('"needs a reviewer": empty dashed-ring slot, eye-off badge, no avatar image/initials', () => {
    useAvatarUrl.mockReturnValue(null)

    const { container } = render(<ReviewerAvatar reviewer={null} isCompleted={false} />)

    expect(screen.getByRole('img', { name: 'Needs a reviewer' })).not.toBeNull()
    // No avatar (no <img>, no initials span) renders for the empty slot.
    expect(container.querySelector('img')).toBeNull()
    const ring = container.querySelector('.outline-dashed')
    expect(ring).not.toBeNull()
    expect(ring?.className).toMatch(/outline-text-muted/)
    // Badge icon: eye-off is the only one drawing the crossed-out "slash" path.
    const slash = container.querySelector('path[d="M2 2l12 12"]')
    expect(slash).not.toBeNull()
  })

  it('"in review": reviewer avatar, solid warning ring, eye badge, aria-label "In review by {name}"', () => {
    useAvatarUrl.mockReturnValue(null)

    const { container } = render(
      <ReviewerAvatar
        reviewer={{ id: 2, name: 'Lan', avatarUrl: null, isDeactivated: false }}
        isCompleted={false}
      />,
    )

    expect(screen.getByRole('img', { name: 'In review by Lan' })).not.toBeNull()
    const ring = container.querySelector('.outline-warning')
    expect(ring).not.toBeNull()
    expect(ring?.className).not.toMatch(/outline-dashed/)
    // The eye badge draws the eyeball circle (eye-off does not).
    const eyeball = container.querySelector('circle[cx="8"][cy="8"][r="1.6"]')
    expect(eyeball).not.toBeNull()
    expect(container.querySelector('path[d="M2 2l12 12"]')).toBeNull()
  })

  it('"review finished": reviewer avatar, solid success ring, check badge, aria-label "Review finished by {name}"', () => {
    useAvatarUrl.mockReturnValue(null)

    const { container } = render(
      <ReviewerAvatar
        reviewer={{ id: 2, name: 'Lan', avatarUrl: null, isDeactivated: false }}
        isCompleted={true}
      />,
    )

    expect(screen.getByRole('img', { name: 'Review finished by Lan' })).not.toBeNull()
    const ring = container.querySelector('.outline-success')
    expect(ring).not.toBeNull()
    expect(ring?.className).not.toMatch(/outline-dashed/)
    const check = container.querySelector('path[stroke-width="2"]')
    expect(check).not.toBeNull()
  })

  it('appends "(deactivated)" to the accessible name, ring/badge unchanged', () => {
    useAvatarUrl.mockReturnValue(null)

    render(
      <ReviewerAvatar
        reviewer={{ id: 2, name: 'Lan', avatarUrl: null, isDeactivated: true }}
        isCompleted={false}
      />,
    )

    expect(screen.getByRole('img', { name: 'In review by Lan (deactivated)' })).not.toBeNull()
  })

  it('shows the same text as a tooltip on keyboard focus, and Escape dismisses it (blurs the trigger)', () => {
    useAvatarUrl.mockReturnValue(null)

    render(
      <ReviewerAvatar
        reviewer={{ id: 2, name: 'Nguyen Thi Minh Chau', avatarUrl: null, isDeactivated: false }}
        isCompleted={false}
      />,
    )

    const trigger = screen.getByRole('img', { name: 'In review by Nguyen Thi Minh Chau' })
    const tooltip = screen.getByRole('tooltip')
    expect(tooltip.textContent).toBe('In review by Nguyen Thi Minh Chau')

    trigger.focus()
    expect(document.activeElement).toBe(trigger)

    fireEvent.keyDown(trigger, { key: 'Escape' })
    expect(document.activeElement).not.toBe(trigger)
  })
})
