import { describe, expect, it } from 'vitest'

import { documentTitle, pageSegments } from './pageSegments'

describe('pageSegments (breadcrumb page part)', () => {
  it.each([
    ['/projects/7/board', ['Board']],
    ['/projects/7/overdue', ['Overdue']],
    ['/projects/7/team-capacity', ['Team capacity']],
    ['/projects/7/reports/team', ['Reports', 'Team']],
    ['/projects/7/reports/me', ['Reports', 'Me']],
    ['/projects/7/settings', ['Project settings']],
    ['/projects/7/settings/members', ['Members']],
    ['/tasks/12', ['#12']],
    ['/projects', ['Projects']],
    ['/my-tasks', ['My tasks']],
    ['/profile', ['Profile']],
    ['/accounts', ['Accounts']],
    ['/nowhere', []],
  ])('%s', (path, expected) => {
    expect(pageSegments(path)).toEqual(expected)
  })

  it('names the report member once known, and holds a placeholder until then', () => {
    expect(pageSegments('/projects/7/reports/members/3', 'Lan')).toEqual(['Reports', 'Lan'])
    expect(pageSegments('/projects/7/reports/members/3')).toEqual(['Reports', '…'])
  })
})

describe('documentTitle (browser tab)', () => {
  it('is "Page - Project - TaskFlow" inside a project', () => {
    expect(documentTitle('/projects/7/board', 'Website Redesign')).toBe('Board - Website Redesign - TaskFlow')
    expect(documentTitle('/projects/7/reports/team', 'Website Redesign')).toBe('Reports - Website Redesign - TaskFlow')
    expect(documentTitle('/tasks/12', 'Website Redesign')).toBe('#12 - Website Redesign - TaskFlow')
  })

  it('is "Page - TaskFlow" elsewhere, and plain TaskFlow with no page', () => {
    expect(documentTitle('/my-tasks', null)).toBe('My tasks - TaskFlow')
    expect(documentTitle('/projects', null)).toBe('Projects - TaskFlow')
    expect(documentTitle('/nowhere', null)).toBe('TaskFlow')
  })

  it('leaves the project out while it is not loaded yet', () => {
    expect(documentTitle('/projects/7/board', null)).toBe('Board - TaskFlow')
  })
})
