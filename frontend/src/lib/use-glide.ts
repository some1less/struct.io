import { useEffect, useRef } from 'react'
import { prepareGlide } from './glide'

// Call `press` in the click that starts a build. The scroll waits for the effect, when the answer is in the DOM.
export function useGlide(loading: boolean, answer: unknown) {
  const target = useRef<HTMLDivElement>(null)
  const pending = useRef<ReturnType<typeof prepareGlide>>(null)

  useEffect(() => {
    if (loading || !pending.current) return
    pending.current(target.current!)
    pending.current = null
  }, [loading, answer])

  const press = () => {
    pending.current = prepareGlide()
  }
  return [target, press] as const
}
