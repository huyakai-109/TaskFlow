/**
 * The last project a user opened, remembered per user on this device and used
 * for the landing redirect and the legacy URL redirects (f12 §11). Local
 * storage can throw (private mode, quota, disabled), so every access is inside
 * try/catch and a failure just means "no remembered project".
 */
const KEY_PREFIX = 'taskflow.lastProject.'

export function readLastProjectId(userId: number | null): number | null {
  if (userId === null) {
    return null
  }

  try {
    const raw = window.localStorage.getItem(`${KEY_PREFIX}${userId}`)
    const parsed = raw === null ? Number.NaN : Number(raw)
    return Number.isInteger(parsed) && parsed > 0 ? parsed : null
  } catch {
    return null
  }
}

export function writeLastProjectId(userId: number | null, projectId: number): void {
  if (userId === null) {
    return
  }

  try {
    window.localStorage.setItem(`${KEY_PREFIX}${userId}`, String(projectId))
  } catch {
    // Storage unavailable: the redirect simply falls back to the Projects page.
  }
}

export function clearLastProjectId(userId: number | null): void {
  if (userId === null) {
    return
  }

  try {
    window.localStorage.removeItem(`${KEY_PREFIX}${userId}`)
  } catch {
    // Nothing to do: see `readLastProjectId`.
  }
}
