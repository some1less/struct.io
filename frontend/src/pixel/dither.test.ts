import { describe, expect, it } from 'vitest'
import { covered, ditherColor } from './dither'

const block = Array.from({ length: 16 }, (_, i) => [i % 4, Math.floor(i / 4)] as const)

describe('dither', () => {
  it('paints the share of a 4x4 block that the density asks for', () => {
    for (const [density, count] of [[0, 0], [0.25, 4], [0.5, 8], [1, 16]]) {
      expect(block.filter(([x, y]) => covered(density, x, y))).toHaveLength(count)
    }
  })

  it('mixes two neighbour colours and never leaves the list', () => {
    const half = block.map(([x, y]) => ditherColor(['a', 'b'], 0.5, x, y))
    expect(half.filter((c) => c === 'b')).toHaveLength(8)
    expect(ditherColor(['a', 'b'], 1, 3, 3)).toBe('b')
  })
})
