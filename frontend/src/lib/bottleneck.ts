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
  balanced: 'CPU and GPU are well-matched — neither holds the other back.',
  'cpu-bound': 'The GPU outclasses the CPU; the processor may limit frame rates.',
  'gpu-bound': 'The CPU outclasses the GPU; the graphics card is the limiting factor.',
  unknown: 'A CPU and GPU are both required to assess balance.',
}

// A partial build can lack the GPU; "Not enough data" would hide that.
export function balanceLabel(result: RecommendationResult, threshold: number): string {
  const reading = readBottleneck(result, threshold)
  return reading.status === 'unknown' && reading.gpuScore === null && reading.cpuScore !== null
    ? 'No GPU in build'
    : STATUS_LABEL[reading.status]
}
