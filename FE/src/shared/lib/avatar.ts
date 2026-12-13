/**
 * Shared avatar helpers — used by the board card and the task detail history
 * timeline (first shared `src/shared/` module: a small cross-feature utility,
 * not a component, so it does not collide with either feature's folder).
 */

export function initialsOf(userName: string): string {
  const initials = Array.from(userName.trim()).slice(0, 2).join('').toUpperCase()
  return initials.length > 0 ? initials : '?'
}

/** A stable background/ink pair per person (`docs/design/SPEC.md` Avatar), from a fixed six-colour palette. */
export function avatarPaletteIndex(userId: number): number {
  // An id that is not a positive integer (0, negative, NaN) would name a token that does not exist and leave the circle unpainted.
  if (!Number.isInteger(userId) || userId < 1) {
    return 1
  }

  return ((userId - 1) % 6) + 1
}
