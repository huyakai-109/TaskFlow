import { useEffect, useRef, useState } from 'react'
import type { KeyboardEvent } from 'react'

const ITEM_SELECTOR = '[role="menuitem"], [role="menuitemradio"]'

/** The items of one menu, not those of a flyout (a nested `role="menu"`) opened inside it. */
function itemsOf(menu: HTMLElement): HTMLElement[] {
  return Array.from(menu.querySelectorAll<HTMLElement>(ITEM_SELECTOR)).filter((item) => item.closest('[role="menu"]') === menu)
}

/**
 * The keyboard and focus behaviour of a menu button (project switcher, account
 * menu): the button's own click (Enter, Space) opens it; on open focus goes to
 * the item marked `aria-current="true"`, else the first `[role="menuitem"]` or `menuitemradio`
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

    const menu = rootRef.current?.querySelector<HTMLElement>('[role="menu"]')
    const items = menu === null || menu === undefined ? [] : itemsOf(menu)
    const active = items.find((item) => item.getAttribute('aria-current') === 'true')
    ;(active ?? items[0])?.focus()
  }, [open, focusKey])

  function close(returnFocus: boolean) {
    setOpen(false)

    if (returnFocus) {
      buttonRef.current?.focus()
    }
  }

  function onMenuKeyDown(event: KeyboardEvent<HTMLElement>) {
    const items = itemsOf(event.currentTarget)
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
