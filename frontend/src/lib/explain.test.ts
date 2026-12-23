import { describe, expect, it } from 'vitest'
import { readBottleneck, type BottleneckReading } from './bottleneck'
import { buildRows, filledRow, type SlotCategory } from './build'
import { explainPart, explainSlot } from './explain'
import { result as buildResult, slot as partSlot } from './test-fixtures'
import type { RecommendationResult, SlotRecommendation } from './types'

const slot = (category: string, extra: Partial<SlotRecommendation> = {}): SlotRecommendation => ({
  category,
  allocatedBudget: 0,
  isPinned: false,
  recommendations: [],
  overallRank: 1,
  overallCount: 9,
  ...extra,
})

const build = (slots: SlotRecommendation[], power: RecommendationResult['power'] = null): RecommendationResult => ({
  purpose: 'Gaming',
  totalBudget: 5000,
  actualTotalPrice: 5000,
  isSuccess: true,
  message: '',
  slots,
  failedSlots: [],
  power,
})

describe('explainSlot', () => {
  const part = (category: string, scoreSource: 'Benchmark' | 'Heuristic' | 'None' = 'Benchmark', extra: Partial<SlotRecommendation> = {}) =>
    slot(category, {
      recommendations: [{ rank: 1, performanceScore: 0.9, scoreSource, component: {} as never }],
      ...extra,
    })
  const inPurpose = (slots: SlotRecommendation[], purpose: string) => ({ ...build(slots), purpose })

  it('gives no reason for a part without a score', () => {
    const psu = part('Psu', 'None', { overallCount: 9 })
    expect(explainSlot(psu, build([psu]), null)).toBeNull()
  })

  describe('best of N in PassMark', () => {
    it('CPU for Gaming uses the single-thread score', () => {
      const cpu = part('Cpu', 'Benchmark', { overallCount: 12 })
      expect(explainSlot(cpu, build([cpu]), null)).toEqual({
        label: 'Best of 12 in PassMark',
        tip: 'Highest PassMark single-thread score (weighted by core count) of 12 processors that fit this build.',
      })
    })

    it('CPU for Work uses the multi-thread score', () => {
      const cpu = part('Cpu', 'Benchmark', { overallCount: 12 })
      expect(explainSlot(cpu, inPurpose([cpu], 'Work'), null)).toEqual({
        label: 'Best of 12 in PassMark',
        tip: 'Highest PassMark multi-thread score of 12 processors that fit this build.',
      })
    })

    it('GPU uses the PassMark score', () => {
      const gpu = part('Gpu', 'Benchmark', { overallCount: 40 })
      expect(explainSlot(gpu, build([gpu]), null)).toEqual({
        label: 'Best of 40 in PassMark',
        tip: 'Highest PassMark score of 40 graphics cards that fit this build.',
      })
    })

    it('CPU for Office uses the single-thread score, like Gaming', () => {
      const cpu = part('Cpu', 'Benchmark', { overallCount: 12 })
      expect(explainSlot(cpu, inPurpose([cpu], 'Office'), null)?.tip).toMatch(/single-thread/)
    })

    it('CPU falls back to best of N when the pair is not a perfect match', () => {
      const cpu = part('Cpu', 'Benchmark', { overallCount: 12 })
      const gpu = slot('Gpu', {
        recommendations: [{ rank: 1, performanceScore: 0.5, scoreSource: 'Benchmark', component: {} as never }],
      })
      expect(explainSlot(cpu, build([cpu, gpu]), readBottleneck(build([cpu, gpu]), 0.15, ['Gaming']))?.label).toBe('Best of 12 in PassMark')
    })

    it('stays off when the score is a heuristic guess', () => {
      const cpu = part('Cpu', 'Heuristic', { overallCount: 12 })
      expect(explainSlot(cpu, inPurpose([cpu], 'Work'), null)).toBeNull()
      const gpu = part('Gpu', 'Heuristic')
      expect(explainSlot(gpu, build([gpu]), null)).toBeNull()
    })

    it('stays off for a pinned part', () => {
      const gpu = part('Gpu', 'Benchmark', { isPinned: true, overallCount: 40 })
      expect(explainSlot(gpu, build([gpu]), null)).toBeNull()
    })

  })

  it('rank 1 of one says nothing', () => {
    const cpu = part('Cpu', 'Benchmark', { overallCount: 1 })
    expect(explainSlot(cpu, build([cpu]), null)).toBeNull()
  })

  it('other ranks say nothing', () => {
    const cpu = part('Cpu', 'Benchmark', { overallRank: 2 })
    expect(explainSlot(cpu, build([cpu]), null)).toBeNull()
  })

  describe('perfect match for the GPU', () => {
    const slots = [
      part('Cpu', 'Benchmark', { overallRank: 3 }),
      part('Gpu', 'Benchmark', { overallRank: 3 }),
    ]
    const reading = (perfect: boolean): BottleneckReading => ({
      status: 'balanced',
      cpuScore: 0.96,
      gpuScore: 0.94,
      gap: 0.02,
      perfect,
    })

    it('shows on the CPU only', () => {
      expect(explainSlot(slots[0], build(slots), reading(true))).toEqual({
        label: 'Perfect match for the GPU',
        tip: 'Processor and graphics card score almost the same in PassMark (difference 2 %). Neither holds the other back.',
      })
      expect(explainSlot(slots[1], build(slots), reading(true))).toBeNull()
    })

    it('stays off when the reading is not perfect or missing', () => {
      expect(explainSlot(slots[0], build(slots), reading(false))).toBeNull()
      expect(explainSlot(slots[0], build(slots), null)).toBeNull()
    })
  })

  it('PSU with headroom says enough power', () => {
    const psu = slot('Psu')
    expect(explainSlot(psu, build([psu], { psuWatts: 750, requiredWatts: 500 }), null)).toEqual({
      label: 'Enough power',
      tip: 'Gives 750 W. This build needs about 500 W.',
    })
  })

  it('a pinned PSU still gets the power fact', () => {
    const psu = slot('Psu', { isPinned: true })
    expect(explainSlot(psu, build([psu], { psuWatts: 750, requiredWatts: 500 }), null)?.label).toBe('Enough power')
  })

  it('PSU below need or without facts says nothing', () => {
    const psu = slot('Psu')
    expect(explainSlot(psu, build([psu], { psuWatts: 400, requiredWatts: 500 }), null)).toBeNull()
    expect(explainSlot(psu, build([psu], null), null)).toBeNull()
  })

  it('PSU shows at exactly 2x need and hides above it', () => {
    const psu = slot('Psu')
    expect(explainSlot(psu, build([psu], { psuWatts: 1000, requiredWatts: 500 }), null)?.label).toBe('Enough power')
    expect(explainSlot(psu, build([psu], { psuWatts: 1001, requiredWatts: 500 }), null)).toBeNull()
  })
})

describe('explainPart', () => {
  function explain(category: SlotCategory, slots: SlotRecommendation[], extra: Partial<RecommendationResult> = {}) {
    const r = buildResult(slots, extra)
    const rows = buildRows(r)
    return explainPart(filledRow(rows, category)!, rows, r, readBottleneck(r, 0.15, ['Gaming']))
  }
  const off = { score: 0.4, source: 'Heuristic' as const }

  it('says that the user chose a pinned part', () => {
    expect(explain('Gpu', [partSlot('Gpu', {}, { isPinned: true })])).toBe('You chose this card. The rest is built around it.')
    expect(explain('Cpu', [partSlot('Cpu', {}, { isPinned: true })])).toBe('You chose this processor.')
    expect(explain('Psu', [partSlot('Psu', {}, { isPinned: true })])).toBe('You chose this power supply.')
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
