import { useEffect, useEffectEvent, type RefObject } from 'react'
import { watchDismiss } from './dismiss'

/** Closes an open panel on Escape, on a click outside and when the keyboard focus leaves it. */
export function useDismiss(
  open: boolean,
  panel: RefObject<HTMLElement | null>,
  close: (byEscape: boolean) => void,
  clickable = '*',
) {
  const dismiss = useEffectEvent(close)

  useEffect(() => {
    if (!open) return
    return watchDismiss(() => panel.current!, (byEscape) => dismiss(byEscape), clickable)
  }, [open, panel, clickable])
}
