import { useEffect, useEffectEvent, type RefObject } from 'react'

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
    // composedPath still holds a row that the click has already removed.
    const outside = (e: Event) => !e.composedPath().includes(panel.current!)
    // Capture phase: a button outside that opens the panel runs after this and wins.
    const onClick = (e: MouseEvent) => outside(e) && (e.target as Element).closest(clickable) && dismiss(false)
    // Keyboard only: closing on the focus of a mouse press would move the layout before the click.
    const onFocus = (e: FocusEvent) => outside(e) && (e.target as Element).matches(':focus-visible') && dismiss(false)
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape' && !e.defaultPrevented) dismiss(true)
    }
    document.addEventListener('click', onClick, true)
    document.addEventListener('focusin', onFocus)
    document.addEventListener('keydown', onKeyDown)
    return () => {
      document.removeEventListener('click', onClick, true)
      document.removeEventListener('focusin', onFocus)
      document.removeEventListener('keydown', onKeyDown)
    }
  }, [open, panel, clickable])
}
