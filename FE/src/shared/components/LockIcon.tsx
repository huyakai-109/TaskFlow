interface LockIconProps {
  size?: number
}

/** Padlock, same drawing as the Done-card / Properties-panel lock; first shared use is the Accounts "Locked" badge (f12). */
export function LockIcon({ size = 12 }: LockIconProps) {
  return (
    <svg aria-hidden="true" className="shrink-0" width={size} height={size} viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <rect x="3" y="7" width="10" height="7" rx="1.5" />
      <path d="M5.5 7V5a2.5 2.5 0 0 1 5 0v2" />
    </svg>
  )
}
