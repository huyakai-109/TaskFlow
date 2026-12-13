import { useState } from 'react'

import { getStoredThemePreference, setThemePreference } from '../lib/themePreference'

export type ThemeChoice = 'light' | 'dark' | 'system'

/**
 * The theme choice for a picker: `'system'` when nothing is stored (the page
 * then follows the OS through `tokens.css`), else `'light'` or `'dark'`.
 * Choosing applies and persists it at once (`themePreference`).
 */
export function useThemePreference(): [ThemeChoice, (next: ThemeChoice) => void] {
  const [choice, setChoice] = useState<ThemeChoice>(() => getStoredThemePreference() ?? 'system')

  function select(next: ThemeChoice) {
    setThemePreference(next === 'system' ? null : next)
    setChoice(next)
  }

  return [choice, select]
}
