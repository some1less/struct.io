import type { Cell } from './cells'
import { covered } from './dither'
import { CODE_SYMBOLS, FLAKES } from './sprites'

export interface Scene {
  resize(width: number, height: number, dpr: number): void
  /** Moves the particles by `dt` seconds and paints the whole canvas. */
  draw(g: CanvasRenderingContext2D, dt: number): void
}

interface Particle {
  x: number
  y: number
  shape: number
  speed: number
  alpha: number
  phase: number
}

const FIRST_ALIEN = 5
const FOG_HEIGHT = 260

const clamp = (v: number) => Math.max(0, Math.min(1, v))

function paintFog(g: CanvasRenderingContext2D, width: number, top: string, bottom: string) {
  const fog = g.createLinearGradient(0, 0, 0, FOG_HEIGHT)
  fog.addColorStop(0, top)
  fog.addColorStop(1, bottom)
  g.fillStyle = fog
  g.fillRect(0, 0, width, FOG_HEIGHT)
}

function paintShape(g: CanvasRenderingContext2D, shape: Cell[], x: number, y: number, size: number) {
  for (const [a, b] of shape) g.fillRect(x + a * size, y + b * size, size, size)
}

/** Gaming: snow out of the fog, with a rare alien. */
export function createSnowScene(): Scene {
  let width = 0
  let height = 0
  let flakes: (Particle & { size: number })[] = []
  const flake = (y = -12) => {
    const shape = Math.random() < 0.035 ? FIRST_ALIEN + Math.floor(Math.random() * 2) : Math.floor(Math.random() * FIRST_ALIEN)
    return {
      x: Math.random() * width,
      y,
      shape,
      size: shape >= FIRST_ALIEN ? 2 : 2 + Number(Math.random() < 0.3),
      speed: 12 + Math.random() * 20,
      alpha: 0.45 + Math.random() * 0.55,
      phase: Math.random() * 6.3,
    }
  }
  return {
    resize(w, h) {
      width = w
      height = h
      flakes = Array.from({ length: Math.round((w * h) / 6500) }, () => flake(Math.random() * h))
    },
    draw(g, dt) {
      g.globalAlpha = 1
      g.fillStyle = '#f6f7f9'
      g.fillRect(0, 0, width, height)
      paintFog(g, width, '#e3e8f1', '#eef1f600')
      g.fillStyle = '#93a1bd'
      flakes.forEach((f, i) => {
        f.y += f.speed * dt
        f.phase += dt * 0.6
        if (f.y > height + 20) flakes[i] = flake()
        g.globalAlpha = f.alpha * clamp((f.y - 10) / 210) * clamp((height - f.y) / 160 + 0.25)
        paintShape(g, FLAKES[f.shape], Math.round(f.x + Math.sin(f.phase) * 9), Math.round(f.y), f.size)
      })
      g.globalAlpha = 1
    },
  }
}

/** Work: a dithered green field with a few drifting code symbols. */
export function createCodeScene(): Scene {
  let width = 0
  let height = 0
  let symbols: Particle[] = []
  const field = document.createElement('canvas')
  const symbol = (y = -20): Particle => ({
    x: Math.random() * width,
    y,
    shape: Math.random() < 0.08 ? 8 : Math.floor(Math.random() * 8),
    speed: 7 + Math.random() * 9,
    alpha: 0.35 + Math.random() * 0.4,
    phase: Math.random() * 6.3,
  })
  return {
    resize(w, h, dpr) {
      width = w
      height = h
      field.width = w * dpr
      field.height = h * dpr
      const g = field.getContext('2d')!
      g.scale(dpr, dpr)
      g.fillStyle = '#e2eee7'
      for (let y = 0; y * 4 < h; y++)
        for (let x = 0; x * 4 < w; x++) if (covered(((y * 4) / h) * 0.6, x, y)) g.fillRect(x * 4, y * 4, 4, 4)
      symbols = Array.from({ length: Math.round((w * h) / 20000) }, () => symbol(Math.random() * h))
    },
    draw(g, dt) {
      g.globalAlpha = 1
      g.fillStyle = '#edf4f0'
      g.fillRect(0, 0, width, height)
      g.drawImage(field, 0, 0, width, height)
      paintFog(g, width, '#d3e6dc', '#edf4f000')
      g.fillStyle = '#7fb39b'
      symbols.forEach((s, i) => {
        s.y += s.speed * dt
        s.phase += dt * 0.4
        if (s.y > height + 20) symbols[i] = symbol()
        g.globalAlpha = s.alpha * clamp((s.y - 10) / 210)
        paintShape(g, CODE_SYMBOLS[s.shape], Math.round(s.x + Math.sin(s.phase) * 6), Math.round(s.y), 3)
      })
      g.globalAlpha = 1
    },
  }
}
