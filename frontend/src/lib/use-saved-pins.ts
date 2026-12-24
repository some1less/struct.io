import { useEffect, useState } from 'react'
import { getComponent } from './api'
import { loadPins, refreshPins, savePins } from './pins'
import type { ComponentDto } from './types'

// My parts, kept in the browser. `onReady` gets them once, at today's prices, and must be stable.
export function useSavedPins(onReady: (pins: ComponentDto[]) => void) {
  const [saved] = useState(loadPins)
  const [pins, setPins] = useState<ComponentDto[]>(saved)
  const [dropped, setDropped] = useState(0)

  useEffect(() => savePins(pins), [pins])

  // If the API is down, saved parts are kept; the build reports the error.
  useEffect(() => {
    let cancelled = false
    void refreshPins(saved, getComponent)
      .catch(() => saved)
      .then((current) => {
        if (cancelled) return
        // Parts added or removed while this ran stay as the user left them.
        setPins((now) => now.flatMap((p) => (saved.includes(p) ? (current.find((c) => c.id === p.id) ?? []) : p)))
        setDropped(saved.length - current.length)
        onReady(current)
      })
    return () => {
      cancelled = true
    }
  }, [saved, onReady])

  return { pins, setPins, dropped, clearDropped: () => setDropped(0) }
}
