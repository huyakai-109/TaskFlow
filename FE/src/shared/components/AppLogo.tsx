import clsx from 'clsx'

type AppLogoSize = 'sm' | 'md'

/** sm: the top bar, drawer and compact places (24px tile, 16px glyph); md: the login page and empty states (32px tile, 20px glyph). */
const sizes: Record<AppLogoSize, { tile: string; glyph: number }> = {
  sm: { tile: 'size-6', glyph: 16 },
  md: { tile: 'size-8', glyph: 20 },
}

/**
 * The TaskFlow mark: the "Steps" glyph on the accent tile, drawn in the
 * on-accent colour so it follows both themes. Decorative; the name next to it
 * (or the link's own label) carries the text. `public/favicon.svg` is the same
 * glyph for the browser tab.
 */
export function AppLogo({ size = 'sm', className }: { size?: AppLogoSize; className?: string }) {
  const { tile, glyph } = sizes[size]

  return (
    <span aria-hidden="true" className={clsx('inline-flex shrink-0 items-center justify-center rounded-logo bg-accent text-on-accent', tile, className)}>
      <svg width={glyph} height={glyph} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.4" strokeLinecap="round" strokeLinejoin="round">
        <path d="M3 20h6v-6h6V8h6" />
        <circle cx="17.5" cy="3.8" r="2.3" fill="currentColor" stroke="none" />
      </svg>
    </span>
  )
}
