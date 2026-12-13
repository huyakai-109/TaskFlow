import clsx from 'clsx'
import { useEffect, useId, useRef, useState } from 'react'
import type { KeyboardEvent } from 'react'
import { Link } from 'react-router-dom'

import { useMeQuery } from '../features/profile/hooks/useMeQuery'
import { Avatar } from '../shared/components/Avatar'
import { ChevronRightIcon, LogOutIcon, SunMoonIcon, UserIcon } from '../shared/components/LineIcons'
import { useLogout } from '../shared/hooks/useLogout'
import { useMenu } from '../shared/hooks/useMenu'
import { useThemePreference } from '../shared/hooks/useThemePreference'
import type { ThemeChoice } from '../shared/hooks/useThemePreference'
import { userLabel } from '../shared/lib/userLabel'

const itemClass =
  'flex w-full cursor-pointer items-center gap-[var(--space-2)] rounded-lg border-0 bg-transparent px-[var(--space-2)] py-[7px] text-left text-[length:var(--font-size-base)] text-text no-underline hover:bg-column max-[600px]:min-h-11'

const THEME_CHOICES: { value: ThemeChoice; label: string }[] = [
  { value: 'light', label: 'Light' },
  { value: 'dark', label: 'Dark' },
  { value: 'system', label: 'System' },
]

/**
 * The Theme row of the account menu and its flyout (shell mock, section 9). The
 * row opens a nested `role="menu"` of radio rows to its left (below it at
 * 390px): on hover, on click, or with ArrowRight / Enter / Space. ArrowLeft or
 * Esc closes only the flyout and returns focus to this row; a second Esc closes
 * the account menu (`useMenu`). Picking a theme applies it and closes both.
 */
function ThemeRow({ theme, onPick }: { theme: ThemeChoice; onPick: (choice: ThemeChoice) => void }) {
  const [open, setOpen] = useState(false)
  const [focusInside, setFocusInside] = useState(false)
  const rowRef = useRef<HTMLButtonElement>(null)
  const flyoutRef = useRef<HTMLDivElement>(null)
  const flyoutId = useId()

  useEffect(() => {
    if (open && focusInside) {
      const radios = flyoutRef.current?.querySelectorAll<HTMLElement>('[role="menuitemradio"]')
      const checked = flyoutRef.current?.querySelector<HTMLElement>('[aria-checked="true"]')
      ;(checked ?? radios?.[0])?.focus()
    }
  }, [open, focusInside])

  function closeFlyout() {
    setOpen(false)
    setFocusInside(false)
    rowRef.current?.focus()
  }

  function onFlyoutKeyDown(event: KeyboardEvent<HTMLElement>) {
    const radios = Array.from(event.currentTarget.querySelectorAll<HTMLElement>('[role="menuitemradio"]'))
    const index = radios.indexOf(document.activeElement as HTMLElement)

    if (event.key === 'ArrowDown') {
      radios[(index + 1) % radios.length]?.focus()
    } else if (event.key === 'ArrowUp') {
      radios[(index - 1 + radios.length) % radios.length]?.focus()
    } else if (event.key === 'Home') {
      radios[0]?.focus()
    } else if (event.key === 'End') {
      radios[radios.length - 1]?.focus()
    } else if (event.key === 'ArrowLeft' || event.key === 'Escape') {
      closeFlyout()
    } else {
      return
    }

    // Handled here: the account menu must not also move or close.
    event.preventDefault()
    event.stopPropagation()
  }

  return (
    <div
      className="relative"
      onMouseEnter={() => setOpen(true)}
      onMouseLeave={() => {
        if (flyoutRef.current?.contains(document.activeElement) !== true) {
          setOpen(false)
        }
      }}
    >
      <button
        type="button"
        ref={rowRef}
        role="menuitem"
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? flyoutId : undefined}
        className={clsx(itemClass, open && 'bg-column')}
        onClick={() => {
          setOpen(true)
          setFocusInside(true)
        }}
        onKeyDown={(event) => {
          if (event.key === 'ArrowRight') {
            event.preventDefault()
            setOpen(true)
            setFocusInside(true)
          }
        }}
      >
        <SunMoonIcon />
        Theme
        <span className="ml-auto text-text-muted">
          <ChevronRightIcon />
        </span>
      </button>

      {open && (
        <div
          id={flyoutId}
          ref={flyoutRef}
          role="menu"
          aria-label="Theme"
          onKeyDown={onFlyoutKeyDown}
          className="absolute top-0 right-[calc(100%+8px)] z-10 w-[176px] rounded-xl border border-border bg-surface-raised p-[6px] shadow-raised max-[600px]:static max-[600px]:mt-[2px] max-[600px]:w-auto max-[600px]:border-0 max-[600px]:bg-transparent max-[600px]:p-0 max-[600px]:pl-[24px] max-[600px]:shadow-none"
        >
          {THEME_CHOICES.map((choice) => (
            <button
              key={choice.value}
              type="button"
              role="menuitemradio"
              aria-checked={theme === choice.value}
              className={itemClass}
              onClick={() => onPick(choice.value)}
            >
              <span
                aria-hidden="true"
                className={clsx(
                  'flex size-[14px] shrink-0 items-center justify-center rounded-pill border',
                  theme === choice.value ? 'border-accent' : 'border-text-muted',
                )}
              >
                {theme === choice.value && <span className="size-[8px] rounded-pill bg-accent" />}
              </span>
              {choice.label}
            </button>
          ))}
        </div>
      )}
    </div>
  )
}

/**
 * The avatar at the far right of the top bar, with the account menu, Jira
 * style (f12 approved shell mock, section 9): a header card (avatar, display
 * name, @username), Profile, Theme (a row with a chevron that opens a
 * Light / Dark / System flyout), a hairline, Log out. This is the only theme
 * control in the shell. Same keyboard behaviour as the project switcher
 * (`useMenu`).
 */
export function AvatarMenu() {
  const meQuery = useMeQuery()
  const logout = useLogout()
  const [theme, setTheme] = useThemePreference()
  const { open, setOpen, rootRef, buttonRef, close, onMenuKeyDown } = useMenu()
  const menuId = useId()
  const me = meQuery.data ?? null
  const name = me === null ? 'Account' : userLabel(me)

  return (
    <div ref={rootRef} className="relative">
      <button
        type="button"
        ref={buttonRef}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? menuId : undefined}
        aria-label={`Account menu, ${name}`}
        className="flex size-9 cursor-pointer items-center justify-center rounded-pill border-0 bg-transparent p-0 hover:bg-column max-[600px]:size-10"
        onClick={() => setOpen((value) => !value)}
      >
        {me !== null ? (
          <Avatar userId={me.id} name={name} avatarUrl={me.avatarUrl} size={28} />
        ) : (
          <span aria-hidden="true" className="size-7 rounded-pill bg-column" />
        )}
      </button>

      {open && (
        <div
          id={menuId}
          role="menu"
          aria-label="Account"
          onKeyDown={onMenuKeyDown}
          className="absolute top-[calc(100%+6px)] right-0 z-50 w-[260px] max-w-[calc(100vw-16px)] rounded-xl border border-border bg-surface-raised shadow-raised"
        >
          {me !== null && (
            <div className="flex items-center gap-[var(--space-3)] rounded-t-xl bg-column px-[var(--space-3)] py-[var(--space-3)]">
              <Avatar userId={me.id} name={name} avatarUrl={me.avatarUrl} size={40} />
              <div className="flex min-w-0 flex-col">
                <span className="truncate font-semibold text-text">{name}</span>
                <span className="truncate text-[length:var(--font-size-xs)] text-text-muted">@{me.userName}</span>
              </div>
            </div>
          )}

          <div className="p-[6px]">
            <Link to="/profile" role="menuitem" className={itemClass} onClick={() => close(false)}>
              <UserIcon />
              Profile
            </Link>

            <ThemeRow theme={theme} onPick={(choice) => { setTheme(choice); close(true) }} />

            <div role="separator" className="mx-[var(--space-1)] my-[6px] h-px bg-border" />

            <button
              type="button"
              role="menuitem"
              className={itemClass}
              onClick={() => {
                close(false)
                logout()
              }}
            >
              <LogOutIcon />
              Log out
            </button>
          </div>
        </div>
      )}
    </div>
  )
}
