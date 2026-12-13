import { useEffect, useRef } from 'react'
import type { RefObject } from 'react'

/**
 * The focus-on-open / Esc-to-close / focus-return pattern `ReopenDialog` and
 * `MoveRefusalDialog` (slice 1.6) each wrote inline. Slice 1.7 adds a third,
 * fourth and fifth dialog that need the same thing, so it is extracted here
 * (coding-standards.md: an abstraction at the second real use, not the
 * first) rather than re-copied a third time. The two 1.6 dialogs are left as
 * they are — no unrelated refactor.
 */
const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'

/**
 * Open dialogs, oldest first. Only the topmost one reacts to Esc and Tab, so a
 * dialog opened from inside the mobile menu drawer closes alone and the drawer
 * stays open behind it.
 */
const openDialogs: symbol[] = []

/**
 * `trapRef` (f12, additive): when given, Tab and Shift+Tab wrap inside that
 * element instead of leaving the dialog, so a keyboard user can never tab
 * into the page behind it. The older dialogs do not pass it and behave as before.
 */
export function useDialogA11y(
  initialFocusRef: RefObject<HTMLElement | null>,
  onClose: () => void,
  isBusy = false,
  trapRef?: RefObject<HTMLElement | null>,
): void {
  const previouslyFocused = useRef<Element | null>(null)

  // Latest callback/flag read from the keydown handler, so the mount effect
  // that sets up focus management can run exactly once.
  const onCloseRef = useRef(onClose)
  const isBusyRef = useRef(isBusy)

  useEffect(() => {
    onCloseRef.current = onClose
    isBusyRef.current = isBusy
  })

  useEffect(() => {
    previouslyFocused.current = document.activeElement
    initialFocusRef.current?.focus()
    const self = Symbol('dialog')
    openDialogs.push(self)

    function onKeyDown(event: KeyboardEvent) {
      if (openDialogs[openDialogs.length - 1] !== self) {
        return
      }

      if (event.key === 'Escape' && !isBusyRef.current) {
        onCloseRef.current()
        return
      }

      if (event.key === 'Tab' && trapRef?.current) {
        const focusable = Array.from(trapRef.current.querySelectorAll<HTMLElement>(FOCUSABLE))

        if (focusable.length === 0) {
          event.preventDefault()
          return
        }

        const first = focusable[0]
        const last = focusable[focusable.length - 1]
        const active = document.activeElement

        if (event.shiftKey && (active === first || !trapRef.current.contains(active))) {
          event.preventDefault()
          last.focus()
        } else if (!event.shiftKey && (active === last || !trapRef.current.contains(active))) {
          event.preventDefault()
          first.focus()
        }
      }
    }

    document.addEventListener('keydown', onKeyDown)

    return () => {
      document.removeEventListener('keydown', onKeyDown)
      openDialogs.splice(openDialogs.indexOf(self), 1)
      if (previouslyFocused.current instanceof HTMLElement) {
        previouslyFocused.current.focus()
      }
    }
  }, [])
}
