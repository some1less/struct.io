import { useEffect, useRef } from 'react'
import { PHRASES } from './headline'
import { createHeadline } from './headline-canvas'
import './pixel.css'

export function PixelHeadline({ paused }: { paused: boolean }) {
  const canvas = useRef<HTMLCanvasElement>(null)
  const headline = useRef<ReturnType<typeof createHeadline>>(null)

  useEffect(() => {
    const created = createHeadline(canvas.current!)
    headline.current = created
    return () => created.destroy()
  }, [])

  useEffect(() => {
    headline.current?.setPaused(paused)
  }, [paused])

  return (
    <h1 className="m-0 h-[104px] w-[860px]">
      <span className="sr-only">Struct. {PHRASES[0]}</span>
      <span aria-hidden="true">
        <canvas ref={canvas} className="mx-auto block" />
      </span>
    </h1>
  )
}
