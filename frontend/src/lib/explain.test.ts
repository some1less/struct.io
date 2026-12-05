import { describe, expect, it } from 'vitest'
import { explainSlot } from './explain'
import type { RecommendationResult, SlotRecommendation } from './types'

const slot = (category: string, extra: Partial<SlotRecommendation> = {}): SlotRecommendation => ({
  category,
  allocatedBudget: 0,
  priceShare: 0.1,
  recommendations: [],
  overallRank: 1,
  overallCount: 9,
  ...extra,
})

const build = (slots: SlotRecommendation[], power?: RecommendationResult['power']): RecommendationResult => ({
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
  it('rank 1 of several says best of N', () => {
    const cooler = slot('Cooler', { overallCount: 12 })
    expect(explainSlot(cooler, build([cooler]))).toEqual({
      label: 'Best of 12',
      tip: 'Out of 12 CPU cooler options that fit this build, this one has the best specs in our rating.',
      tone: 'good',
    })
  })

  it('names PassMark as the measure for CPU and GPU', () => {
    const gpu = slot('Gpu', { overallCount: 40 })
    expect(explainSlot(gpu, build([gpu]))?.tip).toBe(
      'Out of 40 graphics card options that fit this build, this one scores highest in the PassMark speed test.',
    )
  })

  it('rank 1 of one says nothing', () => {
    const cpu = slot('Cpu', { overallCount: 1 })
    expect(explainSlot(cpu, build([cpu]))).toBeNull()
  })

  it('other ranks say nothing', () => {
    const cpu = slot('Cpu', { overallRank: 2 })
    expect(explainSlot(cpu, build([cpu]))).toBeNull()
  })

  it('gives nothing without rank facts (older API)', () => {
    const cpu = slot('Cpu', { overallRank: undefined, overallCount: undefined })
    expect(explainSlot(cpu, build([cpu]))).toBeNull()
  })

  const priced = (category: string, price: number, extra: Partial<SlotRecommendation> = {}) =>
    slot(category, {
      overallRank: 5,
      recommendations: [{ rank: 1, performanceScore: 0.5, component: { price } as never }],
      ...extra,
    })

  it('a cheaper CPU says how much it saved and where the money went', () => {
    const cpu = priced('Cpu', 900, { bestCompatiblePrice: 2650, priceShare: 0.1 })
    const gpu = priced('Gpu', 4400, { overallRank: 1, priceShare: 0.3 })
    const reason = explainSlot(cpu, build([cpu, gpu]))
    expect(reason?.label).toMatch(/^Saves 1\s?750\szł$/)
    expect(reason?.tip).toMatch(
      /^The strongest processor that fits costs 1\s?750\szł more\. The money went to the rest of the build\. The graphics card gets the largest share\.$/,
    )
  })

  it('says so when the saving part is already the biggest share', () => {
    const gpu = priced('Gpu', 4400, { bestCompatiblePrice: 9300, priceShare: 0.4 })
    expect(explainSlot(gpu, build([gpu]))?.tip).toMatch(/This part already gets the largest share of the budget\.$/)
  })

  it('no saving or a non-speed part says nothing', () => {
    const cheaperBest = priced('Gpu', 4400, { bestCompatiblePrice: 4000 })
    const cooler = priced('Cooler', 100, { bestCompatiblePrice: 500 })
    expect(explainSlot(cheaperBest, build([cheaperBest]))).toBeNull()
    expect(explainSlot(cooler, build([cooler]))).toBeNull()
  })

  it('PSU with headroom says enough power', () => {
    const psu = slot('Psu')
    expect(explainSlot(psu, build([psu], { psuWatts: 750, requiredWatts: 500 }))).toEqual({
      label: 'Enough power',
      tip: 'Gives 750 W. This build needs about 500 W.',
      tone: 'good',
    })
  })

  it('PSU below need or without facts falls through to the rank rule', () => {
    const psu = slot('Psu', { overallCount: 5 })
    expect(explainSlot(psu, build([psu], { psuWatts: 400, requiredWatts: 500 }))?.label).toBe('Best of 5')
    expect(explainSlot(psu, build([psu], null))?.label).toBe('Best of 5')
    const second = slot('Psu', { overallRank: 2 })
    expect(explainSlot(second, build([second], { psuWatts: 400, requiredWatts: 500 }))).toBeNull()
  })
})
