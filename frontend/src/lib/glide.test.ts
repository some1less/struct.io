import { afterEach, describe, expect, it, vi } from 'vitest'
import { prepareGlide } from './glide'

function page() {
  const listeners = new Map<string, () => void>()
  const scrollTo = vi.fn()
  vi.stubGlobal('addEventListener', (type: string, fn: () => void) => listeners.set(type, fn))
  vi.stubGlobal('removeEventListener', (type: string) => listeners.delete(type))
  vi.stubGlobal('scrollTo', scrollTo)
  vi.stubGlobal('scrollY', 0)
  vi.stubGlobal('innerHeight', 800)
  vi.stubGlobal('document', { documentElement: { scrollHeight: 3000 } })
  vi.stubGlobal('matchMedia', () => ({ matches: false }))
  vi.stubGlobal('performance', { now: () => 0 })
  vi.stubGlobal('cancelAnimationFrame', () => {})
  let time = 0
  vi.stubGlobal('requestAnimationFrame', (fn: (now: number) => void) => (fn((time += 200)), 1))
  const target = { getBoundingClientRect: () => ({ top: 524 }) } as HTMLElement
  return { listeners, scrollTo, target }
}

describe('prepareGlide', () => {
  afterEach(() => vi.unstubAllGlobals())

  it('ends 24 px above the target and removes its listeners', () => {
    const { listeners, scrollTo, target } = page()
    prepareGlide()(target)
    expect(scrollTo).toHaveBeenLastCalledWith(0, 500)
    expect(listeners.size).toBe(0)
  })

  it('does not scroll after the user touched the page', () => {
    const { listeners, scrollTo, target } = page()
    const glide = prepareGlide()
    listeners.get('wheel')!()
    glide(target)
    expect(scrollTo).not.toHaveBeenCalled()
    expect(listeners.size).toBe(0)
  })
})
