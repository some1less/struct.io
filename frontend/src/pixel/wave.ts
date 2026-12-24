import { bayer } from './dither'
import type { PixelPurpose } from './palette'
import type { Scene } from './scenes'

export interface Point {
  x: number
  y: number
}

const DURATION = 1500
const CELL = 12
const RING = 260

const RING_COLORS: Record<PixelPurpose, string[]> = {
  Gaming: ['#6b46a6', '#375ddb', '#38b6d8', '#e76aa4', '#f2b84b'],
  Work: ['#26795d', '#8fc45a', '#f2b84b', '#e2794f', '#4a9cc9'],
}

const noise = (x: number, y: number) => {
  const n = Math.sin(x * 127.1 + y * 311.7) * 43758.5453
  return n - Math.floor(n)
}

export interface Wave {
  origin: Point
  start: number
  from: Scene
  to: Scene
  colors: string[]
}

export const createWave = (origin: Point, from: Scene, to: Scene, purpose: PixelPurpose): Wave => ({
  origin,
  start: performance.now(),
  from,
  to,
  colors: RING_COLORS[purpose],
})

/** A round pixel front that uncovers the new scene. Returns false when it has finished. */
export function drawWave(g: CanvasRenderingContext2D, wave: Wave, width: number, height: number, dt: number, now: number): boolean {
  const progress = Math.max(0, (now - wave.start) / DURATION)
  if (progress >= 1) return false
  const { x: ox, y: oy } = wave.origin
  const reach = Math.hypot(Math.max(ox, width - ox), Math.max(oy, height - oy)) + RING
  const radius = (1 - (1 - progress) ** 1.8) * reach

  wave.from.draw(g, dt)
  g.save()
  g.beginPath()
  g.arc(ox, oy, Math.max(0, radius - 26), 0, 7)
  g.clip()
  wave.to.draw(g, dt)
  g.restore()

  for (let y = 0; y * CELL < height; y++)
    for (let x = 0; x * CELL < width; x++) {
      const depth = radius - Math.hypot(x * CELL + 6 - ox, y * CELL + 6 - oy)
      if (depth < 0 || depth > RING) continue
      const z = depth / RING
      if (noise(x, y) < (z < 0.12 ? 1 - z / 0.12 : (z - 0.12) / 0.88)) continue
      g.globalAlpha = 0.85 * (1 - z * 0.55)
      g.fillStyle = wave.colors[Math.floor(depth / 52 + bayer(x, y)) % wave.colors.length]
      g.fillRect(x * CELL, y * CELL, CELL - 1, CELL - 1)
    }
  g.globalAlpha = 1
  return true
}
