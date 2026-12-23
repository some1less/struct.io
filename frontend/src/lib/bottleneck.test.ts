import { describe, expect, it } from 'vitest'
import { balanceLabel, balancePosition, balanceUnknownText, balanceVerdict, readBottleneck } from './bottleneck'
import { buildRows } from './build'
import { result, slot } from './test-fixtures'
import type { RecommendationResult } from './types'

function resultWith(scores: Record<string, number>, heuristic: string[] = []): RecommendationResult {
  const slots = Object.entries(scores).map(([category, performanceScore]) => ({
    category,
    allocatedBudget: 0,
    recommendations: [{ rank: 1, performanceScore, scoreSource: heuristic.includes(category) ? 'Heuristic' : 'Benchmark' }],
  }))
  return { purpose: 'Gaming', slots } as unknown as RecommendationResult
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

  it('is unknown without both a CPU and a GPU', () => {
    expect(readBottleneck(resultWith({ Cpu: 0.8 }), 0.15, ['Gaming'])?.status).toBe('unknown')
  })

  it('reads nothing when a part has no score', () => {
    const r = resultWith({ Cpu: 0, Gpu: 0.9 })
    r.slots[0].recommendations[0].scoreSource = 'None'
    expect(readBottleneck(r, 0.15, ['Gaming'])).toBeNull()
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

describe('balancePosition', () => {
  it('puts equal parts in the middle and the threshold on the zone edges', () => {
    expect(balancePosition(0.7, 0.7, 0.15)).toBe(50)
    expect(balancePosition(0.85, 0.7, 0.15)).toBeCloseTo(100 * (2 / 3))
    expect(balancePosition(0.7, 0.85, 0.15)).toBeCloseTo(100 / 3)
  })
  it('keeps the marker on the track for large gaps', () => {
    expect(balancePosition(1, 0, 0.15)).toBe(98)
    expect(balancePosition(0, 1, 0.15)).toBe(2)
  })
})

describe('balanceLabel', () => {
  it('says the GPU is missing instead of "Not enough data"', () => {
    expect(balanceLabel(readBottleneck(resultWith({ Cpu: 0.8 }), 0.15, ['Gaming'])!)).toBe('No GPU in build')
    expect(balanceLabel(readBottleneck(resultWith({}), 0.15, ['Gaming'])!)).toBe('Not enough data')
    expect(balanceLabel(readBottleneck(resultWith({ Cpu: 0.8, Gpu: 0.8 }), 0.15, ['Gaming'])!)).toBe('Balanced')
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
      expect(v.cell).toBeGreaterThanOrEqual(zones[v.zone][0])
      expect(v.cell).toBeLessThanOrEqual(zones[v.zone][1])
    }
    expect(verdict(0.7, 0.7).cell).toBe(16)
    expect(verdict(1, 0).cell).toBe(32)
    expect(verdict(0, 1).cell).toBe(0)
  })

  it('gives no verdict when a score is missing', () => {
    expect(balanceVerdict(readBottleneck(resultWith({ Cpu: 0.8 }), 0.15, ['Gaming'])!, 0.15)).toBeNull()
  })
})

describe('balanceUnknownText', () => {
  const rows = (cpu: 'Benchmark' | 'None', gpu: 'Benchmark' | 'None') =>
    buildRows(result([slot('Cpu', {}, { source: cpu }), slot('Gpu', {}, { source: gpu })]))

  it('names the part PassMark does not know', () => {
    expect(balanceUnknownText(rows('None', 'Benchmark'))).toBe(
      'PassMark has no result for this processor, so we cannot compare it with the card.',
    )
    expect(balanceUnknownText(rows('Benchmark', 'None'))).toBe(
      'PassMark has no result for this card, so we cannot compare it with the processor.',
    )
    expect(balanceUnknownText(rows('None', 'None'))).toBe('PassMark has no result for these two parts, so we cannot compare them.')
    expect(balanceUnknownText(rows('Benchmark', 'Benchmark'))).toBeNull()
  })
})
