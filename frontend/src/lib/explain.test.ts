import { describe, expect, it } from 'vitest'
import { readBottleneck } from './bottleneck'
import { buildRows, filledRow, type SlotCategory } from './build'
import { explainPart } from './explain'
import { result as buildResult, slot as partSlot } from './test-fixtures'
import type { RecommendationResult, SlotRecommendation } from './types'

describe('explainPart', () => {
  function explain(category: SlotCategory, slots: SlotRecommendation[], extra: Partial<RecommendationResult> = {}) {
    // Without a card slot or a failed one, the answer means a build that needs no card.
    const r = buildResult(slots, { failedSlots: [{ category: 'Gpu', reason: '', blockedByIds: [] }], ...extra })
    const rows = buildRows(r)
    return explainPart(filledRow(rows, category)!, rows, r, readBottleneck(r, 0.15, ['Gaming']))
  }
  const off = { score: 0.4, source: 'Heuristic' as const }

  it('says that the user chose a pinned part', () => {
    expect(explain('Gpu', [partSlot('Gpu', {}, { isPinned: true })])).toBe('You chose this card. The rest is built around it.')
    expect(explain('Cpu', [partSlot('Cpu', {}, { isPinned: true })])).toBe('You chose this processor.')
    expect(explain('Psu', [partSlot('Psu', {}, { isPinned: true })])).toBe('You chose this power supply.')
  })

  it('says why the build has no card, also for a pinned processor', () => {
    const text = 'It has its own graphics, so the build needs no graphics card.'
    const rest = [partSlot('Motherboard'), partSlot('Ram')]
    const noCard = { purpose: 'Work', failedSlots: [] }
    expect(explain('Cpu', [partSlot('Cpu', {}, { overallCount: 12 }), ...rest], noCard)).toBe(text)
    expect(explain('Cpu', [partSlot('Cpu', {}, { isPinned: true }), ...rest], noCard)).toBe(text)
  })

  it('power supply: any size that is enough', () => {
    const psu = [partSlot('Psu')]
    expect(explain('Psu', psu, { power: { psuWatts: 1200, requiredWatts: 400.4 } })).toBe('Gives 1200 W. The build needs about 400 W.')
    expect(explain('Psu', psu, { power: { psuWatts: 300, requiredWatts: 400 } })).toBeNull()
    expect(explain('Psu', psu)).toBeNull()
  })

  it('processor that matches the card', () => {
    expect(explain('Cpu', [partSlot('Cpu'), partSlot('Gpu')])).toBe('A good match for the card. Neither holds the other back.')
  })

  it('best card and best processor keep the PassMark sentences', () => {
    expect(explain('Gpu', [partSlot('Gpu', {}, { overallCount: 40 })])).toBe('Highest PassMark score of 40 graphics cards that fit this build.')
    expect(explain('Cpu', [partSlot('Cpu', {}, { overallCount: 12 })], { purpose: 'Work' })).toBe(
      'Highest PassMark multi-thread score of 12 processors that fit this build.',
    )
  })

  it.each(['Gaming', 'Office'])('best processor for %s is judged by the single-thread score', (purpose) => {
    expect(explain('Cpu', [partSlot('Cpu', {}, { overallCount: 12 })], { purpose })).toBe(
      'Highest PassMark single-thread score (weighted by core count) of 12 processors that fit this build.',
    )
  })

  it('names no thread score with tasks picked, because the tasks differ in it', () => {
    expect(explain('Cpu', [partSlot('Cpu', {}, { overallCount: 12 })], { purpose: 'Work', tasks: ['office'] })).toBe(
      'Highest PassMark score of 12 processors that fit this build.',
    )
  })

  it('does not call a part the best when it is the only one or the score is a guess', () => {
    expect(explain('Gpu', [partSlot('Gpu')])).toBeNull()
    expect(explain('Cpu', [partSlot('Cpu', {}, { overallCount: 12, source: 'Heuristic' })])).toBeNull()
    expect(explain('Gpu', [partSlot('Gpu', {}, { overallCount: 40, source: 'Heuristic' })])).toBeNull()
  })

  it('calls only the processor a match, and only for a perfect pair', () => {
    expect(explain('Gpu', [partSlot('Cpu'), partSlot('Gpu')])).toBeNull()
    expect(explain('Cpu', [partSlot('Cpu'), partSlot('Gpu', {}, { score: 0.7 })])).toBeNull()
  })

  it('counts the better parts while the rank is in the top quarter', () => {
    const gpu = (overallRank: number) => [partSlot('Gpu', {}, { overallRank, overallCount: 20 })]
    expect(explain('Gpu', gpu(2))).toBe('Only 1 of the 20 cards that fit this build scores higher in PassMark.')
    expect(explain('Gpu', gpu(6))).toBe('Only 5 of the 20 cards that fit this build score higher in PassMark.')
    expect(explain('Gpu', gpu(7))).toBeNull()
  })

  it('processor falls back to what it fits', () => {
    const cpu = partSlot('Cpu', { Socket: 'AM5', MemoryType: 'DDR4, DDR5' }, { overallRank: 9, overallCount: 9 })
    const slots = [cpu, partSlot('Motherboard', { Socket: 'AM5' }), partSlot('Ram', { Type: 'DDR5' })]
    expect(explain('Cpu', slots, { purpose: 'Work' })).toBe('Fits the motherboard and the memory.')
  })

  it.each([
    ['Ram', 'DDR5, as the motherboard needs.'],
    ['Motherboard', 'Fits the processor and the memory.'],
    ['Cooler', 'Supports the AM5 socket.'],
    ['Case', 'Takes cards up to 400 mm. Yours is 250 mm.'],
  ] as const)('%s', (category, text) => {
    const slots = [
      partSlot('Cpu', { Socket: 'AM5' }, off),
      partSlot('Gpu', { Length: '250' }),
      partSlot('Motherboard', { Socket: 'AM5', RamType: 'DDR5' }),
      partSlot('Ram', { Type: 'DDR5' }),
      partSlot('Cooler', { CpuSockets: 'AM4, AM5' }),
      partSlot('Case', { MaxGpuLength: '400' }),
    ]
    expect(explain(category, slots)).toBe(text)
  })

  it('says nothing when the data proves nothing', () => {
    const bare = ['Cpu', 'Gpu', 'Motherboard', 'Ram', 'Ssd', 'Psu', 'Case', 'Cooler'].map((c) => partSlot(c, {}, off))
    for (const c of ['Cpu', 'Gpu', 'Motherboard', 'Ram', 'Ssd', 'Psu', 'Case', 'Cooler'] as const) expect(explain(c, bare)).toBeNull()
  })
})
