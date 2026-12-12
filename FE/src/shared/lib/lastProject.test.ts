import { afterEach, describe, expect, it, vi } from 'vitest'

import { clearLastProjectId, readLastProjectId, writeLastProjectId } from './lastProject'

afterEach(() => {
  window.localStorage.clear()
  vi.restoreAllMocks()
})

describe('lastProject (per user, this device)', () => {
  it('remembers a project per user', () => {
    writeLastProjectId(1, 7)
    writeLastProjectId(2, 9)

    expect(readLastProjectId(1)).toBe(7)
    expect(readLastProjectId(2)).toBe(9)
  })

  it('returns null for an unknown user, no user, or garbage', () => {
    window.localStorage.setItem('taskflow.lastProject.3', 'abc')

    expect(readLastProjectId(3)).toBeNull()
    expect(readLastProjectId(4)).toBeNull()
    expect(readLastProjectId(null)).toBeNull()
  })

  it('forgets a project', () => {
    writeLastProjectId(1, 7)
    clearLastProjectId(1)

    expect(readLastProjectId(1)).toBeNull()
  })

  it('never throws when storage is unavailable', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('denied')
    })
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('denied')
    })
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(() => {
      throw new Error('denied')
    })

    expect(() => writeLastProjectId(1, 7)).not.toThrow()
    expect(() => clearLastProjectId(1)).not.toThrow()
    expect(readLastProjectId(1)).toBeNull()
  })
})
