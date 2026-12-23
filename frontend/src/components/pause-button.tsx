import { useEffect } from 'react'
import { PixelIcon } from '@/pixel/pixel-icon'

export function PauseButton({ paused, onChange }: { paused: boolean; onChange: (paused: boolean) => void }) {
  useEffect(() => {
    document.documentElement.classList.toggle('px-paused', paused)
  }, [paused])

  return (
    <button
      type="button"
      aria-pressed={paused}
      onClick={() => onChange(!paused)}
      className="fixed top-5 right-5 z-20 flex cursor-pointer items-center gap-2 rounded-lg px-2.5 py-1.5 text-[13px] text-muted hover:bg-surface motion-reduce:hidden"
    >
      <PixelIcon name={paused ? 'play' : 'pause'} className="h-3 w-auto" />
      {paused ? 'Play motion' : 'Pause motion'}
    </button>
  )
}
