import { describe, expect, it } from 'vitest'
import { loadPins, pinPart, pinsTotal, refreshPins, savePins, searchParts, slotOf, unpinPart } from './pins'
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

const gpu = (id: number, name: string, chipset: string): ComponentDto => ({
  ...part(id, 'Gpu', name),
  technicalSpecs: { Chipset: chipset },
})

describe('searchParts', () => {
  const parts = [part(1, 'Gpu', 'GeForce RTX 4070', 'MSI'), part(2, 'Cpu', 'Ryzen 7 7800X3D', 'AMD')]
  const ids = (q: string, items = parts, limit?: number) => searchParts(items, q, limit).results.map((p) => p.id)

  it('matches all words across name, brand and category', () => {
    expect(ids('msi 4070')).toEqual([1])
    expect(ids('cpu ryzen')).toEqual([2])
  })

  it('returns nothing for a blank query and respects the limit, reporting the total', () => {
    expect(searchParts(parts, '  ')).toEqual({ results: [], total: 0 })
    expect(searchParts(parts, 'a', 1)).toMatchObject({ total: 2 })
    expect(ids('a', parts, 1)).toHaveLength(1)
  })

  it('ranks the whole phrase in the name before scattered words, not by catalog order', () => {
    const items = [part(1, 'Gpu', 'RTX Super 4070 Ti'), part(2, 'Gpu', 'Zotac RTX 4070')]
    expect(ids('rtx 4070', items)).toEqual([2, 1])
  })

  it('keeps the best matches under the cap, then groups them by category', () => {
    const items = [
      part(1, 'Cpu', 'Gpu Zed Foo'),
      part(2, 'Gpu', 'Foo Gpu A'),
      part(3, 'Cooler', 'Gpu Bar Foo'),
      part(4, 'Cpu', 'Foo Gpu B'),
    ]
    expect(ids('foo gpu', items, 3)).toEqual([4, 1, 2])
  })

  it('matches Polish category words without diacritics', () => {
    const items = [part(1, 'Motherboard', 'ASUS B650'), part(2, 'Cooler', 'Noctua NH-D15'), part(3, 'Ram', 'Kingston')]
    expect(ids('płyta główna', items)).toEqual([1])
    expect(ids('chlodzenie', items)).toEqual([2])
    expect(ids('pamięć', items)).toEqual([3])
    expect(ids('procesor', [part(1, 'Cpu', 'Ryzen 5')])).toEqual([1])
  })

  it('matches GPU vendor words through the chipset spec', () => {
    const items = [gpu(1, 'ASUS Dual OC 16GB', 'GeForce RTX 5060 Ti'), gpu(2, 'Gigabyte Gaming OC', 'Radeon™ RX 7600')]
    expect(ids('geforce', items)).toEqual([1])
    expect(ids('radeon', items)).toEqual([2])
    expect(ids('karta graficzna', items)).toEqual([1, 2])
  })

  it('tolerates one typo in words of four characters or more', () => {
    expect(ids('rtx 4o70')).toEqual([1])
    expect(ids('geforse')).toEqual([1])
    expect(ids('rzyen')).toEqual([])
    expect(ids('ryzn')).toEqual([2])
  })

  it('does not apply typo tolerance to short words', () => {
    expect(ids('amx')).toEqual([])
  })
})

describe('pinsTotal', () => {
  it('sums the pinned prices', () => {
    expect(pinsTotal([part(1, 'Cpu', 'A'), part(2, 'Gpu', 'B')])).toBe(200)
    expect(pinsTotal([])).toBe(0)
  })
})

describe('saved pins', () => {
  const memory = (initial?: string) => {
    let value = initial
    return { getItem: () => value ?? null, setItem: (_: string, v: string) => (value = v) }
  }

  it('round-trips pins', () => {
    const store = memory()
    savePins([part(1, 'Cpu', 'A')], store)
    expect(loadPins(store).map((p) => p.id)).toEqual([1])
  })

  it('ignores missing, broken or wrongly shaped data', () => {
    expect(loadPins(memory())).toEqual([])
    expect(loadPins(memory('{oops'))).toEqual([])
    expect(loadPins(memory('{"a":1}'))).toEqual([])
    expect(loadPins(memory('[1,null,{"id":"x"}]'))).toEqual([])
  })

  it('keeps one pin per slot from hand-edited data', () => {
    const store = memory()
    savePins([part(1, 'Cpu', 'A'), part(2, 'Cpu', 'B'), part(3, 'Gpu', 'G'), part(3, 'Gpu', 'G')], store)
    expect(loadPins(store).map((p) => p.id)).toEqual([2, 3])
  })

  it('survives a storage that throws', () => {
    const broken = {
      getItem: () => {
        throw new Error('blocked')
      },
      setItem: () => {
        throw new Error('blocked')
      },
    }
    expect(loadPins(broken)).toEqual([])
    expect(() => savePins([], broken)).not.toThrow()
  })
})

describe('refreshPins', () => {
  const catalog = new Map([
    [1, { ...part(1, 'Cpu', 'A'), price: 120 }],
    [2, part(2, 'Gpu', 'Other part after reseed')],
  ])
  const fetchPart = (id: number) => Promise.resolve(catalog.get(id) ?? null)

  it('keeps a pin with the same name and takes the current price', async () => {
    expect(await refreshPins([part(1, 'Cpu', 'A')], fetchPart)).toEqual([catalog.get(1)])
  })

  it('drops a pin whose id is gone or now names another part', async () => {
    expect(await refreshPins([part(2, 'Gpu', 'B'), part(9, 'Ram', 'R')], fetchPart)).toEqual([])
  })

  it('drops the missing part and keeps the rest at the new price', async () => {
    expect(await refreshPins([part(1, 'Cpu', 'A'), part(9, 'Ram', 'R')], fetchPart)).toEqual([catalog.get(1)])
  })

  it('keeps the pins when the API fails', async () => {
    const saved = [part(1, 'Cpu', 'A'), part(9, 'Ram', 'R')]
    const down = (id: number) => (id === 1 ? fetchPart(id) : Promise.reject(new Error('down')))
    expect(await refreshPins(saved, down)).toBe(saved)
  })
})
