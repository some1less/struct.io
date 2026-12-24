import type { CSSProperties } from 'react'

export type PixelPurpose = 'Gaming' | 'Work'

/** Dark to light; the second is the accent, the third the fill. */
export const PURPOSE_COLORS: Record<PixelPurpose, [string, string, string]> = {
  Gaming: ['#553587', '#603d97', '#6b46a6'],
  Work: ['#1a6149', '#1f6d53', '#26795d'],
}

/** Sets the colours of one purpose on an element and everything inside it. */
export function purposeStyle(purpose: PixelPurpose): CSSProperties {
  const [, accent, fill] = PURPOSE_COLORS[purpose]
  const name = purpose.toLowerCase()
  return {
    '--px-accent': accent,
    '--px-fill': fill,
    '--px-mosaic-left': `var(--px-mosaic-${name}-left)`,
    '--px-mosaic-right': `var(--px-mosaic-${name}-right)`,
  } as CSSProperties
}
