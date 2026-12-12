import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

const { getMe, logout } = vi.hoisted(() => ({ getMe: vi.fn(), logout: vi.fn() }))
vi.mock('../api/profile', () => ({ getMe }))
vi.mock('../shared/hooks/useLogout', () => ({ useLogout: () => logout }))

import { AvatarMenu } from './AvatarMenu'

function renderMenu() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={['/projects']}>
        <AvatarMenu />
        <Routes>
          <Route path="/profile" element={<p>profile page</p>} />
          <Route path="*" element={null} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

beforeEach(() => {
  getMe.mockResolvedValue({ id: 1, userName: 'lan', displayName: 'Lan Pham', role: 'Member', avatarUrl: null })
})

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
})

describe('AvatarMenu (approved shell mock, section 1)', () => {
  it('opens on click with Profile and Log out, naming the user', async () => {
    renderMenu()
    const button = await screen.findByRole('button', { name: 'Account menu, Lan Pham' })
    expect(button.getAttribute('aria-haspopup')).toBe('menu')
    expect(button.getAttribute('aria-expanded')).toBe('false')

    fireEvent.click(button)

    expect(button.getAttribute('aria-expanded')).toBe('true')
    expect(screen.getAllByRole('menuitem').map((item) => item.textContent)).toEqual(['Profile', 'Log out'])
    expect(document.activeElement?.textContent).toBe('Profile')
  })

  it('arrow keys move and wrap, Esc closes and returns focus to the avatar', async () => {
    renderMenu()
    const button = await screen.findByRole('button', { name: /^Account menu/ })
    button.focus()
    fireEvent.click(button)
    const items = screen.getAllByRole('menuitem')
    const menu = screen.getByRole('menu')

    fireEvent.keyDown(menu, { key: 'ArrowDown' })
    expect(document.activeElement).toBe(items[1])
    fireEvent.keyDown(menu, { key: 'ArrowDown' })
    expect(document.activeElement).toBe(items[0])
    fireEvent.keyDown(menu, { key: 'Escape' })

    expect(screen.queryByRole('menu')).toBeNull()
    expect(document.activeElement).toBe(button)
  })

  it('Profile navigates to /profile; Log out logs out', async () => {
    renderMenu()
    fireEvent.click(await screen.findByRole('button', { name: /^Account menu/ }))
    fireEvent.click(screen.getByRole('menuitem', { name: 'Profile' }))
    expect(await screen.findByText('profile page')).not.toBeNull()

    fireEvent.click(screen.getByRole('button', { name: /^Account menu/ }))
    fireEvent.click(screen.getByRole('menuitem', { name: 'Log out' }))
    await waitFor(() => expect(logout).toHaveBeenCalledTimes(1))
  })
})
