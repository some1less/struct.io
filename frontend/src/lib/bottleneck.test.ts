import { describe, expect, it } from 'vitest'
import { balancePosition, readBottleneck, shouldShowBottleneck } from './bottleneck'
import type { AppConfig, RecommendationResult } from './types'

function resultWith(scores: Record<string, number>): RecommendationResult {
  const slots = Object.entries(scores).map(([category, performanceScore]) => ({
    category,
    allocatedBudget: 0,
    recommendations: [{ rank: 1, performanceScore, component: {} as never }],
  }))
  return { slots } as unknown as RecommendationResult
}

describe('readBottleneck', () => {
  it('is balanced while the CPU-GPU gap stays within the threshold', () => {
    const r = readBottleneck(resultWith({ Cpu: 0.8, Gpu: 0.9 }), 0.15)
    expect(r.status).toBe('balanced')
    expect(r.gap).toBeCloseTo(0.1)
  })

  it('is gpu-bound when the CPU outclasses the GPU', () => {
    expect(readBottleneck(resultWith({ Cpu: 0.95, Gpu: 0.6 }), 0.15).status).toBe('gpu-bound')
  })

  it('is cpu-bound when the GPU outclasses the CPU', () => {
    expect(readBottleneck(resultWith({ Cpu: 0.5, Gpu: 0.9 }), 0.15).status).toBe('cpu-bound')
  })

  it('uses the threshold it is given', () => {
    expect(readBottleneck(resultWith({ Cpu: 0.8, Gpu: 0.9 }), 0.05).status).toBe('cpu-bound')
  })

  it('is unknown without both a CPU and a GPU', () => {
    expect(readBottleneck(resultWith({ Cpu: 0.8 }), 0.15).status).toBe('unknown')
  })
})

describe('shouldShowBottleneck', () => {
  const config = { bottleneckPurposes: ['Gaming', 'Work'] } as AppConfig
  const result = (purpose: string) => ({ purpose }) as unknown as RecommendationResult

  it('follows the purposes the engine penalises', () => {
    expect(shouldShowBottleneck(config, result('Gaming'))).toBe(true)
    expect(shouldShowBottleneck(config, result('Office'))).toBe(false)
  })

  it('stays hidden until both the config and a result are loaded', () => {
    expect(shouldShowBottleneck(null, result('Gaming'))).toBe(false)
    expect(shouldShowBottleneck(config, null)).toBe(false)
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
