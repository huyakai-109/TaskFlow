import { cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'

import { AppLogo } from './AppLogo'

afterEach(cleanup)

describe('AppLogo', () => {
  it('is the Steps mark on the accent tile, in the on-accent colour, hidden from assistive tech', () => {
    const { container } = render(<AppLogo />)
    const tile = container.firstElementChild as HTMLElement
    const svg = tile.querySelector('svg') as SVGElement

    expect(tile.getAttribute('aria-hidden')).toBe('true')
    expect(tile.className).toContain('bg-accent')
    expect(tile.className).toContain('text-on-accent')
    expect(svg.getAttribute('viewBox')).toBe('0 0 24 24')
    expect(svg.getAttribute('stroke')).toBe('currentColor')
    expect(svg.getAttribute('stroke-width')).toBe('2.4')
    expect(svg.querySelector('path')?.getAttribute('d')).toBe('M3 20h6v-6h6V8h6')
    expect(svg.querySelector('circle')?.getAttribute('fill')).toBe('currentColor')
  })

  it('sm is a 24px tile with a 16px glyph, md a 32px tile with a 20px glyph', () => {
    const sm = render(<AppLogo size="sm" />).container
    expect((sm.firstElementChild as HTMLElement).className).toContain('size-6')
    expect(sm.querySelector('svg')?.getAttribute('width')).toBe('16')
    cleanup()

    const md = render(<AppLogo size="md" />).container
    expect((md.firstElementChild as HTMLElement).className).toContain('size-8')
    expect(md.querySelector('svg')?.getAttribute('width')).toBe('20')
  })
})
