import { afterEach, describe, expect, it, vi } from 'vitest'
import { watchDismiss } from './dismiss'

const panel = {} as HTMLElement

function watch() {
  const listeners = new Map<string, (e: unknown) => void>()
  vi.stubGlobal('document', {
    addEventListener: (type: string, fn: (e: unknown) => void) => listeners.set(type, fn),
    removeEventListener: (type: string, fn: (e: unknown) => void) => listeners.get(type) === fn && listeners.delete(type),
  })
  const close = vi.fn()
  const stop = watchDismiss(() => panel, close, 'button')
  return { listeners, close, stop }
}

const event = (path: unknown[], hit: boolean) => ({
  composedPath: () => path,
  target: { closest: (selector: string) => hit && selector === 'button', matches: () => hit },
})

describe('watchDismiss', () => {
  afterEach(() => vi.unstubAllGlobals())

  it.each([
    ['click', 'on a button outside', [], true, true],
    ['click', 'on empty space outside', [], false, false],
    ['click', 'in the panel', [panel], true, false],
    ['focusin', 'by keyboard outside', [], true, true],
    ['focusin', 'by mouse outside', [], false, false],
    ['focusin', 'in the panel', [panel], true, false],
  ])('%s %s', (type, _where, path, hit, closes) => {
    const { listeners, close } = watch()
    listeners.get(type)!(event(path, hit))
    expect(close.mock.calls).toEqual(closes ? [[false]] : [])
  })

  it.each([
    ['Escape', false, true],
    ['Escape', true, false],
    ['a', false, false],
  ])('key %s, already handled: %s', (key, defaultPrevented, closes) => {
    const { listeners, close } = watch()
    listeners.get('keydown')!({ key, defaultPrevented })
    expect(close.mock.calls).toEqual(closes ? [[true]] : [])
  })

  it('removes its listeners', () => {
    const { listeners, stop } = watch()
    expect(listeners.size).toBe(3)
    stop()
    expect(listeners.size).toBe(0)
  })
})
