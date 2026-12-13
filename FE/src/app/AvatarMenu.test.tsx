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

beforeEach(() => {
  localStorage.clear()
  document.documentElement.removeAttribute('data-theme')
})

describe('AvatarMenu (approved shell mock, sections 1 and 9)', () => {
  it('opens on click with Profile and Log out, naming the user', async () => {
    renderMenu()
    const button = await screen.findByRole('button', { name: 'Account menu, Lan Pham' })
    expect(button.getAttribute('aria-haspopup')).toBe('menu')
    expect(button.getAttribute('aria-expanded')).toBe('false')

    fireEvent.click(button)

    expect(button.getAttribute('aria-expanded')).toBe('true')
    expect(screen.getAllByRole('menuitem').map((item) => item.textContent)).toEqual(['Profile', 'Theme', 'Log out'])
    expect(document.activeElement?.textContent).toBe('Profile')
  })

  it('has a header card with the display name and @username, and an icon on every row', async () => {
    renderMenu()
    fireEvent.click(await screen.findByRole('button', { name: /^Account menu/ }))
    const menu = screen.getByRole('menu', { name: 'Account' })

    expect(menu.textContent).toContain('Lan Pham')
    expect(menu.textContent).toContain('@lan')
    for (const item of screen.getAllByRole('menuitem')) {
      expect(item.querySelector('svg')).not.toBeNull()
    }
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
    expect(document.activeElement).toBe(items[2])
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

  describe('Theme flyout', () => {
    async function openMenu() {
      renderMenu()
      const avatar = await screen.findByRole('button', { name: /^Account menu/ })
      avatar.focus()
      fireEvent.click(avatar)
      return avatar
    }

    it('the Theme row has a chevron and opens a flyout of Light / Dark / System radios on click, the current one selected', async () => {
      await openMenu()
      const row = screen.getByRole('menuitem', { name: 'Theme' })
      expect(row.getAttribute('aria-haspopup')).toBe('menu')
      expect(row.getAttribute('aria-expanded')).toBe('false')
      expect(screen.queryByRole('menuitemradio')).toBeNull()

      fireEvent.click(row)

      expect(row.getAttribute('aria-expanded')).toBe('true')
      const flyout = screen.getByRole('menu', { name: 'Theme' })
      const radios = screen.getAllByRole('menuitemradio')
      expect(radios.map((radio) => radio.textContent)).toEqual(['Light', 'Dark', 'System'])
      expect(radios.map((radio) => radio.getAttribute('aria-checked'))).toEqual(['false', 'false', 'true'])
      expect(flyout.contains(document.activeElement)).toBe(true)
      expect(document.activeElement?.textContent).toBe('System')
    })

    it('opens on hover, and with ArrowRight from the keyboard', async () => {
      await openMenu()
      const row = screen.getByRole('menuitem', { name: 'Theme' })

      fireEvent.mouseEnter(row.parentElement as HTMLElement)
      expect(screen.getByRole('menu', { name: 'Theme' })).not.toBeNull()

      fireEvent.mouseLeave(row.parentElement as HTMLElement)
      expect(screen.queryByRole('menu', { name: 'Theme' })).toBeNull()

      row.focus()
      fireEvent.keyDown(row, { key: 'ArrowRight' })
      expect(screen.getByRole('menu', { name: 'Theme' })).not.toBeNull()
      expect(screen.getAllByRole('menuitemradio').includes(document.activeElement as HTMLElement)).toBe(true)
    })

    it('arrows move inside the flyout only; ArrowLeft closes it and returns focus to the Theme row', async () => {
      await openMenu()
      const row = screen.getByRole('menuitem', { name: 'Theme' })
      fireEvent.click(row)
      const flyout = screen.getByRole('menu', { name: 'Theme' })
      const radios = screen.getAllByRole('menuitemradio')

      fireEvent.keyDown(flyout, { key: 'ArrowDown' })
      expect(document.activeElement).toBe(radios[0])
      fireEvent.keyDown(flyout, { key: 'ArrowUp' })
      expect(document.activeElement).toBe(radios[2])

      fireEvent.keyDown(flyout, { key: 'ArrowLeft' })
      expect(screen.queryByRole('menu', { name: 'Theme' })).toBeNull()
      expect(document.activeElement).toBe(row)
      expect(screen.getByRole('menu', { name: 'Account' })).not.toBeNull()
    })

    it('Esc closes the flyout first (focus to the Theme row), a second Esc closes the menu (focus to the avatar)', async () => {
      const avatar = await openMenu()
      const row = screen.getByRole('menuitem', { name: 'Theme' })
      fireEvent.click(row)

      fireEvent.keyDown(screen.getByRole('menu', { name: 'Theme' }), { key: 'Escape' })
      expect(screen.queryByRole('menu', { name: 'Theme' })).toBeNull()
      expect(document.activeElement).toBe(row)
      expect(screen.getByRole('menu', { name: 'Account' })).not.toBeNull()

      fireEvent.keyDown(screen.getByRole('menu', { name: 'Account' }), { key: 'Escape' })
      expect(screen.queryByRole('menu')).toBeNull()
      expect(document.activeElement).toBe(avatar)
    })

    it('picking a theme applies and saves it and closes both menus, returning focus to the avatar', async () => {
      const avatar = await openMenu()
      fireEvent.click(screen.getByRole('menuitem', { name: 'Theme' }))

      fireEvent.click(screen.getByRole('menuitemradio', { name: 'Dark' }))

      expect(document.documentElement.getAttribute('data-theme')).toBe('dark')
      expect(localStorage.getItem('taskflow:theme')).toBe('dark')
      expect(screen.queryByRole('menu')).toBeNull()
      expect(document.activeElement).toBe(avatar)

      fireEvent.click(avatar)
      fireEvent.click(screen.getByRole('menuitem', { name: 'Theme' }))
      expect(screen.getByRole('menuitemradio', { name: 'Dark' }).getAttribute('aria-checked')).toBe('true')

      fireEvent.click(screen.getByRole('menuitemradio', { name: 'System' }))
      expect(document.documentElement.hasAttribute('data-theme')).toBe(false)
      expect(localStorage.getItem('taskflow:theme')).toBeNull()
    })
  })
})
