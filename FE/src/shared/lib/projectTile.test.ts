import { describe, expect, it } from 'vitest'

import { PROJECT_TILE_COLOURS, projectInitials, projectTileIndex } from './projectTile'

describe('projectInitials', () => {
  it('uses the first letter of the first and the last word, so Project A and Project B differ', () => {
    expect(projectInitials('Project A')).toBe('PA')
    expect(projectInitials('Project B')).toBe('PB')
    expect(projectInitials('Website Redesign')).toBe('WR')
    expect(projectInitials('  mobile   app  ')).toBe('MA')
    expect(projectInitials('AI SDLC pilot')).toBe('AP')
  })

  it('is one letter for a one-word name and a question mark for a blank one', () => {
    expect(projectInitials('Atlas')).toBe('A')
    expect(projectInitials('   ')).toBe('?')
  })
})

describe('projectTileIndex', () => {
  it('is stable, within 1..8, and cycles by id', () => {
    expect(projectTileIndex(1)).toBe(1)
    expect(projectTileIndex(1)).toBe(projectTileIndex(1))
    expect(projectTileIndex(PROJECT_TILE_COLOURS)).toBe(PROJECT_TILE_COLOURS)
    expect(projectTileIndex(PROJECT_TILE_COLOURS + 1)).toBe(1)
    expect(projectTileIndex(1)).not.toBe(projectTileIndex(2))
  })

  it('never names a token that does not exist', () => {
    for (const id of [0, -3, Number.NaN, 1.5]) {
      expect(projectTileIndex(id)).toBe(1)
    }
  })
})
