/** Number of `--project-N-bg` / `--project-N-ink` pairs in `styles/tokens.css`. */
export const PROJECT_TILE_COLOURS = 8

/** A stable colour per project, from its id: 1..8, never 0 or NaN, same value on every screen. */
export function projectTileIndex(projectId: number): number {
  if (!Number.isInteger(projectId) || projectId < 1) {
    return 1
  }

  return ((projectId - 1) % PROJECT_TILE_COLOURS) + 1
}

/**
 * The tile letters: first letter of the first word plus first letter of the last word
 * ("Project A" -> "PA", "Website Redesign" -> "WR"), one letter for a one-word name.
 * That keeps "Project A" and "Project B" apart where a single initial would not.
 */
export function projectInitials(name: string): string {
  const words = name.trim().split(/\s+/).filter((word) => word.length > 0)

  if (words.length === 0) {
    return '?'
  }

  const first = Array.from(words[0])[0]
  const last = words.length > 1 ? Array.from(words[words.length - 1])[0] : ''
  return `${first}${last}`.toUpperCase()
}
