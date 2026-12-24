/** One requestAnimationFrame loop; `dt` is in seconds and capped, so a hidden tab resumes where it stopped. */
export function createLoop(tick: (dt: number, now: number) => void) {
  let id = 0
  let last: number | null = null
  const frame = (now: number) => {
    const dt = last === null ? 0 : Math.min(0.05, Math.max(0, now - last) / 1000)
    last = now
    id = requestAnimationFrame(frame)
    tick(dt, now)
  }
  return {
    run(on: boolean) {
      if (!on) {
        cancelAnimationFrame(id)
        id = 0
      } else if (!id) {
        last = null
        id = requestAnimationFrame(frame)
      }
    },
  }
}

export function watchReducedMotion(onChange: () => void) {
  const query = matchMedia('(prefers-reduced-motion: reduce)')
  query.addEventListener('change', onChange)
  return {
    get reduced() {
      return query.matches
    },
    stop: () => query.removeEventListener('change', onChange),
  }
}
