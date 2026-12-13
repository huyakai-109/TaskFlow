import { cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'

import { ProjectTile } from './ProjectTile'

afterEach(cleanup)

describe('ProjectTile', () => {
  it('shows the initials on the project colour picked by id, the same in every place', () => {
    const { container } = render(
      <>
        <ProjectTile projectId={2} name="Project B" className="size-8" />
        <ProjectTile projectId={2} name="Project B" className="size-5" />
        <ProjectTile projectId={1} name="Project A" className="size-8" />
      </>,
    )
    const [b1, b2, a] = Array.from(container.querySelectorAll('span'))

    expect(b1.textContent).toBe('PB')
    expect(b1.style.backgroundColor).toBe('var(--project-2-bg)')
    expect(b1.style.color).toBe('var(--project-2-ink)')
    expect(b2.style.backgroundColor).toBe(b1.style.backgroundColor)
    expect(a.textContent).toBe('PA')
    expect(a.style.backgroundColor).toBe('var(--project-1-bg)')
  })
})
