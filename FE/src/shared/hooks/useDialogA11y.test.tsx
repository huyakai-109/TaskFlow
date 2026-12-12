import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { useRef } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { useDialogA11y } from './useDialogA11y'

afterEach(() => cleanup())

function Harness({ onClose, trap }: { onClose: () => void; trap: boolean }) {
  const first = useRef<HTMLButtonElement>(null)
  const box = useRef<HTMLDivElement>(null)
  useDialogA11y(first, onClose, false, trap ? box : undefined)

  return (
    <div ref={box}>
      <button ref={first}>first</button>
      <button>second</button>
      <button>last</button>
    </div>
  )
}

describe('useDialogA11y — focus trap (f12, additive)', () => {
  it('focuses the initial element, and Esc closes', () => {
    const onClose = vi.fn()
    render(<Harness onClose={onClose} trap />)

    expect(document.activeElement).toBe(screen.getByText('first'))
    fireEvent.keyDown(document, { key: 'Escape' })
    expect(onClose).toHaveBeenCalledTimes(1)
  })

  it('Tab on the last element wraps to the first, Shift+Tab on the first wraps to the last', () => {
    render(<Harness onClose={vi.fn()} trap />)

    screen.getByText('last').focus()
    fireEvent.keyDown(document, { key: 'Tab' })
    expect(document.activeElement).toBe(screen.getByText('first'))

    fireEvent.keyDown(document, { key: 'Tab', shiftKey: true })
    expect(document.activeElement).toBe(screen.getByText('last'))
  })

  it('does not trap when no trap element is given (older dialogs behave as before)', () => {
    render(<Harness onClose={vi.fn()} trap={false} />)

    screen.getByText('last').focus()
    const notPrevented = fireEvent.keyDown(document, { key: 'Tab' })

    expect(notPrevented).toBe(true)
    expect(document.activeElement).toBe(screen.getByText('last'))
  })
})

describe('useDialogA11y — stacked dialogs (bug fix: Esc closed the mobile drawer behind a Create dialog)', () => {
  function Stack({ outerClose, innerClose, showInner }: { outerClose: () => void; innerClose: () => void; showInner: boolean }) {
    return (
      <>
        <Harness onClose={outerClose} trap />
        {showInner && <Harness onClose={innerClose} trap />}
      </>
    )
  }

  it('Esc closes only the topmost dialog; the one behind reacts again once it is gone', () => {
    const outer = vi.fn()
    const inner = vi.fn()
    const { rerender } = render(<Stack outerClose={outer} innerClose={inner} showInner />)

    fireEvent.keyDown(document, { key: 'Escape' })
    expect(inner).toHaveBeenCalledTimes(1)
    expect(outer).not.toHaveBeenCalled()

    rerender(<Stack outerClose={outer} innerClose={inner} showInner={false} />)
    fireEvent.keyDown(document, { key: 'Escape' })
    expect(outer).toHaveBeenCalledTimes(1)
  })
})
