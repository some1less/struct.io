import { describe, expect, it } from 'vitest'
import { balanceUnknownText, balanceVerdict, readBottleneck } from './bottleneck'
import { result, slot } from './test-fixtures'
import type { RecommendationResult } from './types'

function resultWith(scores: Record<string, number>, heuristic: string[] = []): RecommendationResult {
  const slots = Object.entries(scores).map(([category, performanceScore]) => ({
    category,
    allocatedBudget: 0,
    recommendations: [{ rank: 1, performanceScore, scoreSource: heuristic.includes(category) ? 'Heuristic' : 'Benchmark' }],
  }))
  return { purpose: 'Gaming', slots, games: [] } as unknown as RecommendationResult
}

describe('readBottleneck', () => {
  it('is balanced while the CPU-GPU gap stays within the threshold', () => {
    const r = readBottleneck(resultWith({ Cpu: 0.8, Gpu: 0.9 }), 0.15, ['Gaming'])!
    expect(r.status).toBe('balanced')
    expect(r.gap).toBeCloseTo(0.1)
  })

  it('is gpu-bound when the CPU outclasses the GPU', () => {
    expect(readBottleneck(resultWith({ Cpu: 0.95, Gpu: 0.6 }), 0.15, ['Gaming'])?.status).toBe('gpu-bound')
  })

  it('is cpu-bound when the GPU outclasses the CPU', () => {
    expect(readBottleneck(resultWith({ Cpu: 0.5, Gpu: 0.9 }), 0.15, ['Gaming'])?.status).toBe('cpu-bound')
  })

  it('uses the threshold it is given', () => {
    expect(readBottleneck(resultWith({ Cpu: 0.8, Gpu: 0.9 }), 0.05, ['Gaming'])?.status).toBe('cpu-bound')
  })

  it('gives no reading without both a CPU and a GPU', () => {
    expect(readBottleneck(resultWith({ Cpu: 0.8 }), 0.15, ['Gaming'])).toBeNull()
    expect(readBottleneck(resultWith({ Gpu: 0.8 }), 0.15, ['Gaming'])).toBeNull()
  })

  it('gives no reading for an unscored processor without a card', () => {
    const r = resultWith({ Cpu: 0 })
    r.slots[0].recommendations[0].scoreSource = 'None'
    expect(readBottleneck(r, 0.15, ['Gaming'])).toBeNull()
  })

  it('is unknown, with no score for the unscored part', () => {
    const r = resultWith({ Cpu: 0, Gpu: 0.9 })
    r.slots[0].recommendations[0].scoreSource = 'None'
    expect(readBottleneck(r, 0.15, ['Gaming'])).toMatchObject({ status: 'unknown', cpuScore: null, gpuScore: 0.9 })
  })
})

describe('perfect match', () => {
  const pair = (cpuScore: number, gpuScore: number, heuristic: string[] = []) =>
    resultWith({ Cpu: cpuScore, Gpu: gpuScore }, heuristic)

  it('is perfect within a third of the threshold', () => {
    expect(readBottleneck(pair(0.96, 0.94), 0.15, ['Gaming'])?.perfect).toBe(true)
  })

  it('is not perfect when only balanced', () => {
    expect(readBottleneck(pair(0.86, 0.73), 0.15, ['Gaming'])?.perfect).toBe(false)
  })

  it('is not perfect when a score is a heuristic guess, not PassMark', () => {
    expect(readBottleneck(pair(0.95, 0.95, ['Cpu']), 0.15, ['Gaming'])?.perfect).toBe(false)
    expect(readBottleneck(pair(0.95, 0.95, ['Gpu']), 0.15, ['Gaming'])?.perfect).toBe(false)
  })

  it('follows the purposes list (#43)', () => {
    const work = { ...pair(0.58, 0.57), purpose: 'Work' as const }
    expect(readBottleneck(work, 0.15, ['Gaming', 'Work'])).not.toBeNull()
    expect(readBottleneck(work, 0.15, ['Gaming'])).toBeNull()
  })
})

describe('balanceVerdict', () => {
  const verdict = (cpu: number, gpu: number) => balanceVerdict(readBottleneck(resultWith({ Cpu: cpu, Gpu: gpu }), 0.15, ['Gaming'])!, 0.15)!

  it.each([
    [0.8, 0.77, 'balanced', 'Processor and graphics card match', 'Both are about equally strong.'],
    [0.8, 0.72, 'balanced', 'Processor and graphics card match', 'The card is a little weaker, but neither part holds the other back much.'],
    [0.72, 0.8, 'balanced', 'Processor and graphics card match', 'The processor is a little weaker, but neither part holds the other back much.'],
    [0.8, 0.67, 'balanced', 'A match, but close to the limit', 'The card is weaker than the processor, but still in the balanced zone.'],
    [0.67, 0.8, 'balanced', 'A match, but close to the limit', 'The processor is weaker than the card, but still in the balanced zone.'],
    [0.5, 0.9, 'cpu-weak', 'The processor is too weak for this card', 'In games, the card will wait for the processor. You pay for speed that you will not get.'],
    [0.9, 0.5, 'gpu-weak', 'The graphics card is too weak for this processor', 'In games, the card will set the speed. The processor will wait for it.'],
  ])('cpu %s, gpu %s', (cpu, gpu, zone, title, text) => {
    expect(verdict(cpu, gpu)).toMatchObject({ zone, title, text })
  })

  it('keeps the cell inside the zone of the verdict', () => {
    const zones = { 'cpu-weak': [0, 10], balanced: [11, 21], 'gpu-weak': [22, 32] }
    for (let cpu = 0; cpu <= 100; cpu++) {
      const v = verdict(cpu / 100, 0.5)
      expect(v.cell!).toBeGreaterThanOrEqual(zones[v.zone][0])
      expect(v.cell!).toBeLessThanOrEqual(zones[v.zone][1])
    }
    expect(verdict(0.7, 0.7).cell).toBe(16)
    expect(verdict(1, 0).cell).toBe(32)
    expect(verdict(0, 1).cell).toBe(0)
  })

  it('gives no verdict when a score is missing', () => {
    const r = resultWith({ Cpu: 0.8, Gpu: 0 })
    r.slots[1].recommendations[0].scoreSource = 'None'
    expect(balanceVerdict(readBottleneck(r, 0.15, ['Gaming'])!, 0.15)).toBeNull()
  })
})

describe('a build for picked games', () => {
  const reading = (cpu: number, gpu: number, isPinned = false) => {
    const slots = [slot('Cpu', {}, { score: cpu, isPinned }), slot('Gpu', {}, { score: gpu })]
    return readBottleneck(result(slots, { games: ['a'] }), 0.15, ['Gaming'])!
  }

  it('is for the games only when the user pinned neither part', () => {
    expect(reading(0.9, 0.5).forGames).toBe(true)
    expect(reading(0.9, 0.5, true).forGames).toBe(false)
    expect(balanceVerdict(reading(0.9, 0.5, true), 0.15)).toMatchObject({ title: 'The graphics card is too weak for this processor' })
  })

  it.each([
    [0.9, 0.5, 'The processor is stronger than the graphics card'],
    [0.5, 0.9, 'The graphics card is stronger than the processor'],
  ])('states the gap without a scale: cpu %s, gpu %s', (cpu, gpu, title) => {
    expect(balanceVerdict(reading(cpu, gpu), 0.15)).toMatchObject({
      title,
      text: 'With games picked, we build for the games, not for an even balance.',
      cell: null,
    })
  })

  it('keeps the usual verdict and scale within the threshold', () => {
    expect(balanceVerdict(reading(0.8, 0.77), 0.15)).toMatchObject({ title: 'Processor and graphics card match', cell: 17 })
  })
})

describe('balanceUnknownText', () => {
  const text = (cpu: 'Benchmark' | 'None', gpu: 'Benchmark' | 'None') =>
    balanceUnknownText(readBottleneck(result([slot('Cpu', {}, { source: cpu }), slot('Gpu', {}, { source: gpu })]), 0.15, ['Gaming'])!)

  it('names the part PassMark does not know', () => {
    expect(text('None', 'Benchmark')).toBe(
      'PassMark has no result for this processor, so we cannot compare it with the card.',
    )
    expect(text('Benchmark', 'None')).toBe(
      'PassMark has no result for this card, so we cannot compare it with the processor.',
    )
    expect(text('None', 'None')).toBe('PassMark has no result for these two parts, so we cannot compare them.')
    expect(text('Benchmark', 'Benchmark')).toBeNull()
  })
})
