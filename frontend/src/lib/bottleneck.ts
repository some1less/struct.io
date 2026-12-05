import type { AppConfig, Purpose, RecommendationResult } from './types'

// Reproduces the engine's CPU<->GPU bottleneck term (BuildObjective / ObjectiveSettings):
//   gap = |cpuScore - gpuScore|, penalty applies once gap exceeds the configured threshold.

export type BottleneckStatus = 'balanced' | 'cpu-bound' | 'gpu-bound' | 'unknown'

export interface BottleneckReading {
  status: BottleneckStatus
  cpuScore: number | null
  gpuScore: number | null
  gap: number
}

function scoreFor(result: RecommendationResult, category: string): number | null {
  const slot = result.slots.find(
    (s) => s.category.toLowerCase() === category.toLowerCase(),
  )
  const top = slot?.recommendations.find((r) => r.rank === 1) ?? slot?.recommendations[0]
  return top ? top.performanceScore : null
}

export function readBottleneck(
  result: RecommendationResult,
  threshold: number,
): BottleneckReading {
  const cpuScore = scoreFor(result, 'Cpu')
  const gpuScore = scoreFor(result, 'Gpu')

  if (cpuScore === null || gpuScore === null) {
    return { status: 'unknown', cpuScore, gpuScore, gap: 0 }
  }

  const gap = Math.abs(cpuScore - gpuScore)
  let status: BottleneckStatus = 'balanced'
  if (gap > threshold) {
    status = cpuScore > gpuScore ? 'gpu-bound' : 'cpu-bound'
  }
  return { status, cpuScore, gpuScore, gap }
}

// The engine leaves some purposes (Office) out of the penalty, so the meter would judge what it ignores.
export function shouldShowBottleneck(
  config: AppConfig | null,
  result: RecommendationResult | null,
): boolean {
  return !!config && !!result && config.bottleneckPurposes.includes(result.purpose as Purpose)
}

export const STATUS_LABEL: Record<BottleneckStatus, string> = {
  balanced: 'Balanced',
  'cpu-bound': 'CPU bottleneck',
  'gpu-bound': 'GPU bottleneck',
  unknown: 'Not enough data',
}

export const STATUS_BLURB: Record<BottleneckStatus, string> = {
  balanced: 'Processor and graphics card are a good match. Neither holds the other back.',
  'cpu-bound': 'The graphics card is much stronger than the processor. In games, the processor will hold it back.',
  'gpu-bound': 'The processor is much stronger than the graphics card. In games, the graphics card will set the speed.',
  unknown: 'We need both a processor and a graphics card to judge the balance.',
}

const clamp = (n: number, lo: number, hi: number) => Math.min(hi, Math.max(lo, n))

// Percent along the balance meter: 50 = equal, the middle third (±threshold) is the balanced zone,
// right = the CPU outclasses the GPU (gpu-bound), left = cpu-bound.
export function balancePosition(cpuScore: number, gpuScore: number, threshold: number): number {
  return clamp(50 + ((cpuScore - gpuScore) / (3 * threshold)) * 50, 2, 98)
}
