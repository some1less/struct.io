import type { Cell } from './cells'

export const PHRASES = [
  'Build your own PC',
  'Imagine it first',
  'Now price it',
  'Something has to give',
  'Keep what you will use',
  'The rest can wait',
  'Live with it a while',
  'Take it apart',
  'Build it again',
  'Done, for now',
]

/** The font grid: rows from `top` to `bottom`, `cols` wide, the same for every phrase. */
export interface Grid {
  cols: number
  top: number
  bottom: number
}

export type Put = (x: number, y: number, accent: boolean) => void

const PRINT_MS = 1000
const COOL_MS = 160
export const LAYERS_MS = PRINT_MS + COOL_MS

export const drawRest = (phrase: Cell[], put: Put) => {
  for (const [x, y] of phrase) put(x, y, false)
}

/** "Layer by layer": a print head goes left and right, bottom to top, and lays `next` over `prev`. */
export function drawLayers(prev: Cell[], next: Cell[], { cols, top, bottom }: Grid, t: number, put: Put) {
  const rowMs = PRINT_MS / (bottom - top + 1)
  const row = Math.floor(t / rowMs)
  const along = (t / rowMs - row) * cols
  const headY = bottom - row
  const leftToRight = row % 2 === 0
  const head = leftToRight ? along : cols - along
  const done = t >= PRINT_MS
  const laid = (x: number, y: number) => done || y > headY || (y === headY && (leftToRight ? x < head : x > head))

  for (const [x, y] of prev) if (!laid(x, y)) put(x, y, false)
  for (const [x, y] of next) {
    if (laid(x, y)) put(x, y, t < LAYERS_MS && (done ? y <= top + 1 : y < headY + 3))
  }
  if (done) return
  const length = Math.max(4, cols >> 4)
  for (let i = 0; i < length; i++) {
    const x = Math.round(head) - (length >> 1) + i
    if (x >= 0 && x < cols) put(x, headY, true)
  }
}
