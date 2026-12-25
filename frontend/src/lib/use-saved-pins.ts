import { useCallback, useEffect, useState } from 'react'
import { getComponent } from './api'
import { loadPins, refreshPins, savePins } from './pins'
import type { ComponentDto } from './types'

// My parts, kept in the browser. `onReady` gets them once, at today's prices, and must be stable.
export function useSavedPins(onReady: (pins: ComponentDto[]) => void) {
  const [saved] = useState(loadPins)
  const [pins, setPins] = useState<ComponentDto[]>(saved)
  const [dropped, setDropped] = useState(0)

  useEffect(() => savePins(pins), [pins])

  const refresh = useCallback(
    (asked: ComponentDto[]) =>
      refreshPins(asked, getComponent).then((current) => {
        // Parts added or removed while this ran stay as the user left them.
        setPins((now) => now.flatMap((p) => (asked.includes(p) ? (current.find((c) => c.id === p.id) ?? []) : p)))
        setDropped(asked.length - current.length)
        return current
      }),
    [],
  )

  useEffect(() => {
    let cancelled = false
    void refresh(saved).then((current) => {
      if (!cancelled) onReady(current)
    })
    return () => {
      cancelled = true
    }
  }, [saved, refresh, onReady])

  return { pins, setPins, refresh, dropped, clearDropped: () => setDropped(0) }
}
