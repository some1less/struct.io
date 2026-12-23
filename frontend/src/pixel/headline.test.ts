import { describe, expect, it } from 'vitest'
import type { Cell } from './cells'
import { drawLayers, drawRest, LAYERS_MS, type Put } from './headline'

const grid = { cols: 40, top: -3, bottom: 6 }
const prev: Cell[] = [[0, -3], [5, 6], [39, 0]]
const next: Cell[] = [[1, -3], [5, 6], [20, 2]]

const frame = (draw: (put: Put) => void) => {
  const painted: string[] = []
  draw((x, y, accent) => painted.push(`${x},${y},${accent}`))
  return painted.sort()
}

describe('headline plan', () => {
  it('ends exactly on the next phrase', () => {
    expect(frame((put) => drawLayers(prev, next, grid, LAYERS_MS, put))).toEqual(frame((put) => drawRest(next, put)))
  })
})
