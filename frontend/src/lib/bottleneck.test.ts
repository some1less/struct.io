import { describe, expect, it } from 'vitest'
import { balanceLabel, balancePosition, readBottleneck } from './bottleneck'
import type { RecommendationResult } from './types'

function resultWith(scores: Record<string, number>, specs: Record<string, Record<string, string>> = {}): RecommendationResult {
  const slots = Object.entries(scores).map(([category, performanceScore]) => ({
    category,
    allocatedBudget: 0,
    recommendations: [{ rank: 1, performanceScore, component: { technicalSpecs: specs[category] ?? {} } }],
  }))
  return { purpose: 'Gaming', slots } as unknown as RecommendationResult
}

describe('readBottleneck', () => {
  it('is balanced while the CPU-GPU gap stays within the threshold', () => {
    const r = readBottleneck(resultWith({ Cpu: 0.8, Gpu: 0.9 }), 0.15)!
    expect(r.status).toBe('balanced')
    expect(r.gap).toBeCloseTo(0.1)
  })

  it('is gpu-bound when the CPU outclasses the GPU', () => {
    expect(readBottleneck(resultWith({ Cpu: 0.95, Gpu: 0.6 }), 0.15)?.status).toBe('gpu-bound')
  })

  it('is cpu-bound when the GPU outclasses the CPU', () => {
    expect(readBottleneck(resultWith({ Cpu: 0.5, Gpu: 0.9 }), 0.15)?.status).toBe('cpu-bound')
  })

  it('uses the threshold it is given', () => {
    expect(readBottleneck(resultWith({ Cpu: 0.8, Gpu: 0.9 }), 0.05)?.status).toBe('cpu-bound')
  })

  it('is unknown without both a CPU and a GPU', () => {
    expect(readBottleneck(resultWith({ Cpu: 0.8 }), 0.15)?.status).toBe('unknown')
  })
})

describe('perfect match', () => {
  const pair = (cpuScore: number, gpuScore: number, cpuSpecs: Record<string, string> = { SingleThreadScore: '0.9' }) =>
    resultWith({ Cpu: cpuScore, Gpu: gpuScore }, { Cpu: cpuSpecs, Gpu: { BenchmarkScore: '0.9' } })

  it('is perfect within a third of the threshold', () => {
    expect(readBottleneck(pair(0.96, 0.94), 0.15)?.perfect).toBe(true)
  })

  it('is not perfect when only balanced', () => {
    expect(readBottleneck(pair(0.86, 0.73), 0.15)?.perfect).toBe(false)
  })

  it('is not perfect when a score is a heuristic guess, not PassMark', () => {
    expect(readBottleneck(pair(0.95, 0.95, {}), 0.15)?.perfect).toBe(false)
    expect(readBottleneck(pair(0.95, 0.95, { SingleThreadScore: 'n/a' }), 0.15)?.perfect).toBe(false)
  })

  it('is null for Work, where i9 + RX 6500 XT read as balanced (#43)', () => {
    expect(readBottleneck({ ...pair(0.58, 0.57), purpose: 'Work' }, 0.15)).toBeNull()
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
    expect(balanceLabel(readBottleneck(resultWith({ Cpu: 0.8 }), 0.15)!)).toBe('No GPU in build')
    expect(balanceLabel(readBottleneck(resultWith({}), 0.15)!)).toBe('Not enough data')
    expect(balanceLabel(readBottleneck(resultWith({ Cpu: 0.8, Gpu: 0.8 }), 0.15)!)).toBe('Balanced')
  })
})
