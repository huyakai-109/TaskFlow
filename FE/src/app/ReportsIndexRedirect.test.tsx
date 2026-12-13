import { cleanup, render, screen } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterEach, describe, expect, it } from 'vitest'

import { MANAGER_PERMISSIONS, MEMBER_PERMISSIONS } from '../test/projectFixtures'
import { TestProject } from '../test/TestProject'

import { ReportsIndexRedirect } from './ReportsIndexRedirect'

afterEach(() => cleanup())

function renderRedirect(permissions: string[] | null) {
  const routes = (
    <Routes>
      <Route path="/projects/1/reports" element={<ReportsIndexRedirect />} />
      <Route path="/projects/1/reports/team" element={<p>team screen</p>} />
      <Route path="/projects/1/reports/me" element={<p>me screen</p>} />
    </Routes>
  )

  render(
    <MemoryRouter initialEntries={['/projects/1/reports']}>
      {permissions === null ? routes : <TestProject project={{ myPermissions: permissions }}>{routes}</TestProject>}
    </MemoryRouter>,
  )
}

describe('ReportsIndexRedirect — decides from the project\'s myPermissions (f12 §5), not the token', () => {
  it('does not redirect while the project is not loaded', () => {
    renderRedirect(null)

    expect(screen.queryByText('team screen')).toBeNull()
    expect(screen.queryByText('me screen')).toBeNull()
    expect(screen.getByRole('status').textContent).toMatch(/checking your access/i)
  })

  it('redirects a project Manager (ViewReports) to the project\'s team report', () => {
    renderRedirect(MANAGER_PERMISSIONS)

    expect(screen.getByText('team screen')).not.toBeNull()
  })

  it('redirects a project Member (no ViewReports) to their own report', () => {
    renderRedirect(MEMBER_PERMISSIONS)

    expect(screen.getByText('me screen')).not.toBeNull()
  })
})
