// Calls `close` on Escape, on a click outside the panel and when the keyboard focus leaves it, until the returned function runs.
export function watchDismiss(panel: () => HTMLElement, close: (byEscape: boolean) => void, clickable: string): () => void {
  // composedPath still holds a row that the click has already removed.
  const outside = (e: Event) => !e.composedPath().includes(panel())
  // Capture phase: a button outside that opens the panel runs after this and wins.
  const onClick = (e: MouseEvent) => outside(e) && (e.target as Element).closest(clickable) && close(false)
  // Keyboard only: closing on the focus of a mouse press would move the layout before the click.
  const onFocus = (e: FocusEvent) => outside(e) && (e.target as Element).matches(':focus-visible') && close(false)
  const onKeyDown = (e: KeyboardEvent) => {
    if (e.key === 'Escape' && !e.defaultPrevented) close(true)
  }
  document.addEventListener('click', onClick, true)
  document.addEventListener('focusin', onFocus)
  document.addEventListener('keydown', onKeyDown)
  return () => {
    document.removeEventListener('click', onClick, true)
    document.removeEventListener('focusin', onFocus)
    document.removeEventListener('keydown', onKeyDown)
  }
}
