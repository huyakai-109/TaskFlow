import { useEffect, useRef, useState } from 'react'
import type { KeyboardEvent } from 'react'

/**
 * The keyboard and focus behaviour of a menu button (project switcher, account
 * menu): the button's own click (Enter, Space) opens it; on open focus goes to
 * the item marked `aria-current="true"`, else the first `[role="menuitem"]`
 * (and again when `focusKey` changes, so a list that arrives after opening
 * still gets the right item focused, unless the user has already moved);
 * ArrowUp/ArrowDown/Home/End move; Escape closes, stops there (it never
 * reaches a layer behind) and returns focus to the button; Tab closes; a
 * pointer press outside closes.
 */
export function useMenu(focusKey: unknown = null) {
  const [open, setOpen] = useState(false)
  const rootRef = useRef<HTMLDivElement>(null)
  const buttonRef = useRef<HTMLButtonElement>(null)
  const movedRef = useRef(false)

  useEffect(() => {
    if (!open) {
      return
    }

    function onPointerDown(event: PointerEvent) {
      if (event.target instanceof Node && rootRef.current?.contains(event.target) !== true) {
        setOpen(false)
      }
    }

    document.addEventListener('pointerdown', onPointerDown)
    return () => document.removeEventListener('pointerdown', onPointerDown)
  }, [open])

  useEffect(() => {
    if (!open) {
      movedRef.current = false
      return
    }

    if (movedRef.current) {
      return
    }

    const items = rootRef.current?.querySelectorAll<HTMLElement>('[role="menuitem"]')
    const active = rootRef.current?.querySelector<HTMLElement>('[role="menuitem"][aria-current="true"]')
    ;(active ?? items?.[0])?.focus()
  }, [open, focusKey])

  function close(returnFocus: boolean) {
    setOpen(false)

    if (returnFocus) {
      buttonRef.current?.focus()
    }
  }

  function onMenuKeyDown(event: KeyboardEvent<HTMLElement>) {
    const items = Array.from(event.currentTarget.querySelectorAll<HTMLElement>('[role="menuitem"]'))
    const index = items.indexOf(document.activeElement as HTMLElement)

    if (['ArrowDown', 'ArrowUp', 'Home', 'End'].includes(event.key)) {
      movedRef.current = true
    }

    if (event.key === 'ArrowDown') {
      event.preventDefault()
      items[(index + 1) % items.length]?.focus()
    } else if (event.key === 'ArrowUp') {
      event.preventDefault()
      items[(index - 1 + items.length) % items.length]?.focus()
    } else if (event.key === 'Home') {
      event.preventDefault()
      items[0]?.focus()
    } else if (event.key === 'End') {
      event.preventDefault()
      items[items.length - 1]?.focus()
    } else if (event.key === 'Escape') {
      event.preventDefault()
      event.stopPropagation()
      close(true)
    } else if (event.key === 'Tab') {
      setOpen(false)
    }
  }

  return { open, setOpen, rootRef, buttonRef, close, onMenuKeyDown }
}
