import { useEffect, useRef } from 'react'
import { createBackground } from './background'
import type { PixelPurpose } from './palette'
import type { Point } from './wave'
import './pixel.css'

interface Props {
  purpose: PixelPurpose
  /** Viewport point of the pressed tile; the wave starts there when the purpose changes. */
  waveFrom: Point | null
  paused: boolean
}

export function PixelBackground({ purpose, waveFrom, paused }: Props) {
  const canvas = useRef<HTMLCanvasElement>(null)
  const background = useRef<ReturnType<typeof createBackground>>(null)

  useEffect(() => {
    const created = createBackground(canvas.current!)
    background.current = created
    return () => created.destroy()
  }, [])

  useEffect(() => {
    background.current?.update(purpose, waveFrom, paused)
  }, [purpose, waveFrom, paused])

  return (
    <div aria-hidden="true">
      <canvas ref={canvas} className="px-bg" />
    </div>
  )
}
