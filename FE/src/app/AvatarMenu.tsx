import { useId } from 'react'
import { Link } from 'react-router-dom'

import { useMeQuery } from '../features/profile/hooks/useMeQuery'
import { Avatar } from '../shared/components/Avatar'
import { useLogout } from '../shared/hooks/useLogout'
import { useMenu } from '../shared/hooks/useMenu'
import { userLabel } from '../shared/lib/userLabel'

const itemClass =
  'flex w-full cursor-pointer items-center gap-[var(--space-2)] rounded-lg border-0 bg-transparent px-[var(--space-2)] py-[7px] text-left text-[length:var(--font-size-base)] text-text no-underline hover:bg-column max-[600px]:min-h-11'

/**
 * The avatar at the far right of the top bar, with the account menu: Profile
 * and Log out (f12 approved shell mock, section 1; the sidebar no longer has a
 * profile block). Same keyboard behaviour as the project switcher (`useMenu`).
 */
export function AvatarMenu() {
  const meQuery = useMeQuery()
  const logout = useLogout()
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
          className="absolute top-[calc(100%+6px)] right-0 z-50 w-[220px] rounded-xl border border-border bg-surface-raised p-[6px] shadow-raised"
        >
          {me !== null && (
            <div className="truncate px-[var(--space-2)] pt-[4px] pb-[6px] text-[length:var(--font-size-xs)] text-text-muted">{name}</div>
          )}
          <Link to="/profile" role="menuitem" className={itemClass} onClick={() => close(false)}>
            Profile
          </Link>
          <button
            type="button"
            role="menuitem"
            className={itemClass}
            onClick={() => {
              close(false)
              logout()
            }}
          >
            Log out
          </button>
        </div>
      )}
    </div>
  )
}
