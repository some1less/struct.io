import { describe, expect, it } from 'vitest'
import { pinPart, searchParts, slotOf, unpinPart } from './pins'
import type { ComponentDto } from './types'

const part = (id: number, category: string, name: string, brand = 'Acme'): ComponentDto => ({
  id,
  name,
  category,
  brand,
  price: 100,
  technicalSpecs: {},
})

describe('pinPart', () => {
  it('adds a part in a new slot', () => {
    expect(pinPart([part(1, 'Cpu', 'A')], part(2, 'Gpu', 'B')).map((p) => p.id)).toEqual([1, 2])
  })

  it('replaces the pin in the same slot', () => {
    expect(pinPart([part(1, 'Cpu', 'A')], part(3, 'Cpu', 'C')).map((p) => p.id)).toEqual([3])
  })

  it('treats HDD and SSD as one slot', () => {
    expect(slotOf('Hdd')).toBe('Ssd')
    expect(pinPart([part(1, 'Ssd', 'S')], part(2, 'Hdd', 'H')).map((p) => p.id)).toEqual([2])
    expect(pinPart([part(2, 'Hdd', 'H')], part(1, 'Ssd', 'S')).map((p) => p.id)).toEqual([1])
  })
})

describe('unpinPart', () => {
  it('removes by id', () => {
    expect(unpinPart([part(1, 'Cpu', 'A'), part(2, 'Gpu', 'B')], 1).map((p) => p.id)).toEqual([2])
  })
})

describe('searchParts', () => {
  const parts = [part(1, 'Gpu', 'GeForce RTX 4070', 'MSI'), part(2, 'Cpu', 'Ryzen 7 7800X3D', 'AMD')]

  it('matches all words across name, brand and category', () => {
    expect(searchParts(parts, 'msi 4070').map((p) => p.id)).toEqual([1])
    expect(searchParts(parts, 'cpu ryzen').map((p) => p.id)).toEqual([2])
  })

  it('returns nothing for a blank query and respects the limit', () => {
    expect(searchParts(parts, '  ')).toEqual([])
    expect(searchParts(parts, 'a', 1)).toHaveLength(1)
  })
})
