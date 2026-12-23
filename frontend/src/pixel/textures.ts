import { covered, ditherColor } from './dither'
import { PURPOSE_COLORS, type PixelPurpose } from './palette'
import { BUG, CODE_LINES, PROMPT } from './sprites'
import './pixel.css'

type Paint = (g: CanvasRenderingContext2D) => void

function url(width: number, height: number, paint: Paint): string {
  const canvas = document.createElement('canvas')
  canvas.width = width
  canvas.height = height
  paint(canvas.getContext('2d')!)
  return `url(${canvas.toDataURL()})`
}

function square(g: CanvasRenderingContext2D, color: string, x: number, y: number, size: number) {
  g.fillStyle = color
  g.fillRect(x * size, y * size, size, size)
}

/** A vertical dithered gradient, 4 cells wide, repeated along x. */
const gradient = (colors: string[], rows: number, size: number) =>
  url(4 * size, rows * size, (g) => {
    for (let y = 0; y < rows; y++)
      for (let x = 0; x < 4; x++) square(g, ditherColor(colors, (1 - y / (rows - 1)) * 2, x, y), x, y, size)
  })

/** One big dithered figure; `scale` cells per bitmap pixel. */
const creature = (shape: string[], scale: number, size: number, colors: string[]) => {
  const width = shape[0].length * scale
  const height = shape.length * scale
  return url(width * size, height * size, (g) => {
    for (let y = 0; y < height; y++)
      for (let x = 0; x < width; x++) {
        if (shape[Math.floor(y / scale)][Math.floor(x / scale)] !== '#') continue
        const level = (1 - y / (height - 1)) * (colors.length - 1)
        square(g, ditherColor(colors, level, x, y), x, y, size)
      }
  })
}

const codeLines = (color: string, strength: number) =>
  url(288, 198, (g) => {
    g.fillStyle = color
    CODE_LINES.forEach(([indent, words], line) => {
      g.globalAlpha = strength * ((line + 1) / CODE_LINES.length) ** 1.4
      for (let copy = 0; copy < 2; copy++) {
        let x = 3 + indent + copy * 25
        for (const word of words) {
          g.fillRect(x * 6, (line * 3 + 1) * 6, word * 6, 6)
          x += word + 1
        }
      }
    })
  })

/** 9 frames of square blocks, dense at one end. Frame 0 is still; 1-8 send a wave to the middle. */
const mosaic = ([dark, mid]: string[], light: string, flip: boolean) => {
  const columns = 28
  const rows = 7
  const random = (x: number, y: number, seed: number) => {
    let v = (x * 374761393 + y * 668265263 + seed * 2147483) | 0
    v = Math.imul(v ^ (v >>> 13), 1274126177)
    return ((v ^ (v >>> 16)) >>> 0) / 4294967296
  }
  return url(columns * 8, rows * 8 * 9, (g) => {
    for (let frame = 0; frame < 9; frame++)
      for (let y = 0; y < rows; y++)
        for (let x = 0; x < columns; x++) {
          const behind = frame ? (x - (frame - 1) * 3.5 + columns) % columns : 0
          const wave = frame && behind < 7 ? 0.7 * (1 - behind / 7) * (1 - x / columns / 1.2) : 0
          if (random(x, y, 1) > 0.92 * (1 - x / columns) ** 1.25 + wave) continue
          const tone = random(x, y, 2)
          square(g, tone < 0.42 ? dark : tone < 0.86 ? mid : light, flip ? columns - 1 - x : x, frame * rows + y, 8)
        }
  })
}

/** The dither along the running strip. */
const band = (color: string) =>
  url(12, 36, (g) => {
    g.globalAlpha = 0.35
    for (let y = 0; y < 12; y++)
      for (let x = 0; x < 4; x++) if (covered((y / 12) * 0.55, x, y)) square(g, color, x, y, 3)
  })

const MOSAIC_LIGHT: Record<PixelPurpose, string> = { Gaming: '#7a55b5', Work: '#328a6b' }

function draw(): Record<string, string> {
  const { Gaming, Work } = PURPOSE_COLORS
  const vars: Record<string, string> = {
    '--px-tile-gaming': gradient(Gaming, 14, 8),
    '--px-tile-gaming-off': gradient(['#dcdfe6', '#e6e8ee', '#f0f1f4'], 14, 8),
    '--px-tile-gaming-base': Gaming[2],
    '--px-tile-work': codeLines(Work[0], 0.6),
    '--px-tile-work-off': codeLines('#c9ced9', 0.6),
    '--px-tile-work-base': Work[2],
    '--px-sign-gaming': creature(BUG, 5, 4, ['#3f2468', '#48297a', '#53328c']),
    '--px-sign-work': creature(PROMPT, 4, 4, ['#124836', '#16543f', '#1b6249']),
    '--px-panel': gradient(['#dfe2ea', '#e9ebf1', '#f3f4f7'], 14, 4),
    '--px-band-light': band('#fff'),
    '--px-band-dark': band('#7a0f2a'),
  }
  for (const purpose of ['Gaming', 'Work'] as const) {
    const name = `--px-mosaic-${purpose.toLowerCase()}`
    vars[`${name}-left`] = mosaic(PURPOSE_COLORS[purpose], MOSAIC_LIGHT[purpose], false)
    vars[`${name}-right`] = mosaic(PURPOSE_COLORS[purpose], MOSAIC_LIGHT[purpose], true)
  }
  return vars
}

let drawn: Record<string, string> | null = null

/** Draws the textures once and sets the variables that pixel.css reads. */
export function applyTextures(root: HTMLElement): void {
  drawn ??= draw()
  for (const [name, value] of Object.entries(drawn)) root.style.setProperty(name, value)
}
