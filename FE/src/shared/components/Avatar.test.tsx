import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { Avatar } from './Avatar'

const { useAvatarUrl } = vi.hoisted(() => ({ useAvatarUrl: vi.fn() }))

vi.mock('../hooks/useAvatarUrl', () => ({ useAvatarUrl }))

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
})

/**
 * Investigation finding (brief's "avatar fallback check"): the user "QA
 * Renamed" rendered as a solid black circle instead of initials. The avatar
 * request itself was not inspected directly (no running backend this
 * session — `fetchAuthenticatedBlob` is mocked everywhere in this test
 * suite), but the code path is clear: `useAvatarUrl` turns *any* response
 * body into an object URL via `URL.createObjectURL`, including an empty
 * body, a non-image content type, or a 404 page — it never checks the
 * bytes decode as an image. The `<img>` element then fails to decode and
 * paints as a solid colour inside the circular `object-fit: cover` frame
 * (a classic broken-image symptom, not a legitimately black picture) —
 * there was no `onError` handler to catch that and fall back to initials.
 * Fixed in `Avatar.tsx`; this test fails without that fix (no `onError`
 * handler means the broken `<img>` stays mounted forever).
 */
describe('Avatar — falls back to initials when the image fails to decode', () => {
  it('renders the initials fallback once the <img> fires onError', () => {
    useAvatarUrl.mockReturnValue('blob:broken')

    const { container } = render(<Avatar userId={7} name="QA Renamed" avatarUrl="/api/v1/users/7/avatar?v=1" size={32} />)

    const img = container.querySelector('img')
    expect(img).not.toBeNull()

    fireEvent.error(img!)

    expect(container.querySelector('img')).toBeNull()
    expect(screen.getByText('QA')).not.toBeNull()
  })

  it('renders the real image while it has not failed', () => {
    useAvatarUrl.mockReturnValue('blob:good')

    const { container } = render(<Avatar userId={7} name="QA Renamed" avatarUrl="/api/v1/users/7/avatar?v=1" size={32} />)

    expect(container.querySelector('img')).not.toBeNull()
    expect(screen.queryByText('QA')).toBeNull()
  })

  it('falls back to initials immediately when there is no avatar at all', () => {
    useAvatarUrl.mockReturnValue(null)

    render(<Avatar userId={7} name="QA Renamed" avatarUrl={null} size={32} />)

    expect(screen.getByText('QA')).not.toBeNull()
  })
})

describe('Avatar - the initials fallback is always painted', () => {
  it('shows initials on a palette colour for a user with no image', () => {
    useAvatarUrl.mockReturnValue(null)

    const { container } = render(<Avatar userId={9} name="qa_verify_user" avatarUrl={null} size={28} />)
    const circle = container.querySelector('span')!

    expect(circle.textContent).toBe('QA')
    expect(circle.style.backgroundColor).toBe('var(--avatar-3-bg)')
    expect(circle.style.color).toBe('var(--avatar-3-ink)')
  })

  it('is deterministic: the same user gets the same colour twice, an unusable id still gets a real token, a blank name shows ?', () => {
    useAvatarUrl.mockReturnValue(null)

    const { container } = render(
      <>
        <Avatar userId={9} name="qa_verify_user" avatarUrl={null} size={28} />
        <Avatar userId={9} name="qa_verify_user" avatarUrl={null} size={20} />
        <Avatar userId={0} name="   " avatarUrl={null} size={28} />
      </>,
    )
    const [first, second, odd] = Array.from(container.querySelectorAll('span'))

    expect(second.style.backgroundColor).toBe(first.style.backgroundColor)
    expect(odd.style.backgroundColor).toBe('var(--avatar-1-bg)')
    expect(odd.textContent).toBe('?')
  })

  it('treats an image that loads with no pixels as failed', () => {
    useAvatarUrl.mockReturnValue('blob:empty')

    const { container } = render(<Avatar userId={7} name="QA Renamed" avatarUrl="/api/v1/users/7/avatar?v=1" size={32} />)
    fireEvent.load(container.querySelector('img')!)

    expect(container.querySelector('img')).toBeNull()
    expect(screen.getByText('QA')).not.toBeNull()
  })

  it('treats a 1px placeholder image as failed, but keeps a real picture', () => {
    useAvatarUrl.mockReturnValue('blob:pixel')
    const sized = (img: HTMLImageElement, size: number) => {
      Object.defineProperty(img, 'naturalWidth', { value: size })
      Object.defineProperty(img, 'naturalHeight', { value: size })
    }

    const tiny = render(<Avatar userId={7} name="QA Renamed" avatarUrl="/api/v1/users/7/avatar?v=1" size={32} />)
    const pixel = tiny.container.querySelector('img')!
    sized(pixel, 1)
    fireEvent.load(pixel)
    expect(tiny.container.querySelector('img')).toBeNull()
    tiny.unmount()

    const real = render(<Avatar userId={7} name="QA Renamed" avatarUrl="/api/v1/users/7/avatar?v=2" size={32} />)
    const photo = real.container.querySelector('img')!
    sized(photo, 128)
    fireEvent.load(photo)
    expect(real.container.querySelector('img')).not.toBeNull()
  })
})
