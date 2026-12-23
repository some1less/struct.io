const BAYER = [
  [0, 8, 2, 10],
  [12, 4, 14, 6],
  [3, 11, 1, 9],
  [15, 7, 13, 5],
]

/** Ordered-dither threshold of a cell, 0..15/16. */
export const bayer = (x: number, y: number) => BAYER[y & 3][x & 3] / 16

/** `level` is a fractional index into `colors`; the Bayer matrix mixes the neighbours. */
export const ditherColor = (colors: readonly string[], level: number, x: number, y: number) =>
  colors[Math.min(colors.length - 1, Math.floor(level + bayer(x, y)))]

/** Whether a cell is painted when an area is `density` (0..1) full. */
export const covered = (density: number, x: number, y: number) => density > bayer(x, y) + 1 / 32
