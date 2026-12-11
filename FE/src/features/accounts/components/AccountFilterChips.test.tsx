import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { AccountFilterChips } from './AccountFilterChips'

afterEach(cleanup)

describe('AccountFilterChips', () => {
  it('prints zero as 0, marks the selected chip, and reports the chosen filter', () => {
    const onChange = vi.fn()
    render(<AccountFilterChips value="all" counts={{ all: 3, locked: 0, deactivated: 1 }} onChange={onChange} />)

    expect(screen.getByRole('button', { name: 'All 3' }).getAttribute('aria-pressed')).toBe('true')
    fireEvent.click(screen.getByRole('button', { name: 'Locked 0' }))

    expect(onChange).toHaveBeenCalledWith('locked')
  })
})
