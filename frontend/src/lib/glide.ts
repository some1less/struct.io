const INPUTS = ['wheel', 'touchstart', 'pointerdown', 'keydown'] as const
const DURATION = 600
const GAP = 24

// Call on the press; the returned function scrolls, unless the user has touched anything since then.
export function prepareGlide(): (target: HTMLElement) => void {
  let cancelled = false
  let frame = 0
  const stop = () => {
    cancelled = true
    cancelAnimationFrame(frame)
    forget()
  }
  const forget = () => INPUTS.forEach((type) => removeEventListener(type, stop, true))
  INPUTS.forEach((type) => addEventListener(type, stop, { capture: true, passive: true }))

  return (target) => {
    if (cancelled) return
    const from = scrollY
    // Read on every frame: the page can still grow or shrink while we move.
    const top = () =>
      Math.min(target.getBoundingClientRect().top + scrollY - GAP, document.documentElement.scrollHeight - innerHeight)
    if (matchMedia('(prefers-reduced-motion: reduce)').matches) {
      forget()
      scrollTo(0, top())
      return
    }
    const start = performance.now()
    const step = (now: number) => {
      const t = Math.min(1, Math.max(0, (now - start) / DURATION))
      const eased = t < 0.5 ? 4 * t ** 3 : 1 - (2 - 2 * t) ** 3 / 2
      scrollTo(0, from + (top() - from) * eased)
      if (t < 1) frame = requestAnimationFrame(step)
      else forget()
    }
    frame = requestAnimationFrame(step)
  }
}
