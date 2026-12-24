import fontUrl from './ark-pixel.woff2'
import type { Cell } from './cells'
import { drawLayers, drawRest, LAYERS_MS, PHRASES, type Grid, type Put } from './headline'
import { createLoop, watchReducedMotion } from './motion'

const FONT = 'Ark Pixel'
// Not an @font-face rule: Safari can miss the rule on the first load, and the headline is then drawn in a fallback font.
const font = new FontFace(FONT, `url(${fontUrl})`)
const EM = 10 // design pixels per em: one cell of the bitmap grid
const SAMPLE = 8 // canvas pixels per cell while reading a glyph
const UP = 13
const ROWS = 17
const LIFT = 6 // empty rows above the text
const WIDTH = 860
const HEIGHT = 104
const REST_MS = 3200
const INK = '#111318'
const ACCENT = '#707072'

interface Phrase {
  width: number
  cells: Cell[]
}

/** Turns the font outlines into grid cells. */
function rasterizer() {
  const probe = document.createElement('canvas').getContext('2d', { willReadFrequently: true })!
  const cache = new Map<string, Phrase>()
  const size = EM * SAMPLE
  const columns = EM * 2

  const glyph = (ch: string): Phrase => {
    const known = cache.get(ch)
    if (known) return known
    probe.canvas.width = columns * SAMPLE
    probe.canvas.height = ROWS * SAMPLE
    probe.font = `${size}px "${FONT}"`
    probe.fillText(ch, 0, UP * SAMPLE)
    const width = Math.round(probe.measureText(ch).width / SAMPLE)
    const { data } = probe.getImageData(0, 0, columns * SAMPLE, ROWS * SAMPLE)
    const found: Cell[] = []
    for (let y = 0; y < ROWS; y++)
      for (let x = 0; x < columns; x++) {
        const centre = (y * SAMPLE + SAMPLE / 2) * columns * SAMPLE + x * SAMPLE + SAMPLE / 2
        if (data[centre * 4 + 3] > 127) found.push([x, y - UP])
      }
    const result = { width, cells: found }
    cache.set(ch, result)
    return result
  }

  return (text: string): Phrase => {
    let width = 0
    const found: Cell[] = []
    for (const ch of text) {
      const letter = glyph(ch)
      for (const [x, y] of letter.cells) found.push([x + width, y])
      width += letter.width
    }
    return { width, cells: found }
  }
}

/** One grid for all phrases, so a change never moves the page. */
function typeset() {
  const phrases = PHRASES.map(rasterizer())
  const ys = phrases.flatMap((p) => p.cells.map(([, y]) => y))
  const counts = phrases.map((p) => p.cells.length)
  const grid: Grid = {
    cols: Math.max(...phrases.map((p) => p.width)),
    top: Math.min(...ys),
    bottom: Math.max(...ys),
  }
  // The mockup keeps room below for its other motions; the cell size depends on it.
  const shelf = Math.ceil((Math.max(...counts) - Math.min(...counts)) / grid.cols)
  return {
    grid,
    rows: LIFT + grid.bottom - grid.top + 1 + 2 + shelf,
    phrases: phrases.map(({ width, cells }) => {
      const indent = Math.round((grid.cols - width) / 2)
      return cells.map(([x, y]): Cell => [x + indent, y])
    }),
  }
}

export function createHeadline(canvas: HTMLCanvasElement) {
  const g = canvas.getContext('2d')!
  let text: ReturnType<typeof typeset> | null = null
  let cell = 1
  let index = 0
  let printing = false
  let held = 0
  let paused = false
  let destroyed = false

  const put: Put = (x, y, accent) => {
    g.fillStyle = accent ? ACCENT : INK
    g.fillRect(Math.round(x) * cell, (Math.round(y) - text!.grid.top + LIFT) * cell, cell, cell)
  }

  const paint = () => {
    if (!text) return
    const { phrases, grid } = text
    g.clearRect(0, 0, canvas.width, canvas.height)
    if (printing) {
      const previous = (index + phrases.length - 1) % phrases.length
      drawLayers(phrases[previous], phrases[index], grid, held, put)
    } else {
      drawRest(phrases[index], put)
    }
  }

  const loop = createLoop((dt) => {
    held += dt * 1000
    if (printing) {
      if (held >= LAYERS_MS) {
        printing = false
        held = 0
      }
      paint()
    } else if (held >= REST_MS) {
      index = (index + 1) % PHRASES.length
      printing = true
      held = 0
      paint()
    }
  })
  const motion = watchReducedMotion(sync)

  /** Stopping settles on a whole phrase, never on a half-printed one. */
  function sync() {
    if (!text) return
    const moving = !paused && !motion.reduced
    if (!moving) {
      printing = false
      held = 0
      if (motion.reduced) index = 0
      paint()
    }
    loop.run(moving)
  }

  function layout() {
    if (!text) return
    const dpr = window.devicePixelRatio || 1
    cell = Math.max(1, Math.floor(Math.min((WIDTH * dpr) / text.grid.cols, (HEIGHT * dpr) / text.rows)))
    canvas.width = text.grid.cols * cell
    canvas.height = text.rows * cell
    canvas.style.width = `${canvas.width / dpr}px`
    canvas.style.height = `${canvas.height / dpr}px`
    paint()
  }

  window.addEventListener('resize', layout)
  font.load().then(
    () => {
      if (destroyed) return
      document.fonts.add(font)
      text = typeset()
      layout()
      sync()
    },
    // Without the font the canvas stays empty; the h1 still has its text for screen readers.
    () => {},
  )

  return {
    setPaused(next: boolean) {
      paused = next
      sync()
    },
    destroy() {
      destroyed = true
      loop.run(false)
      motion.stop()
      window.removeEventListener('resize', layout)
    },
  }
}
