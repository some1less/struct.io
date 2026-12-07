import type { ComponentDto, RecommendationResult, SlotRecommendation } from './types'

// Reproduces the engine's CPU<->GPU bottleneck term (BuildObjective / ObjectiveSettings):
//   gap = |cpuScore - gpuScore|, penalty applies once gap exceeds the configured threshold.

// A "perfect match" sits within this share of the threshold.
export const PERFECT_SHARE = 1 / 3

export type BottleneckStatus = 'balanced' | 'cpu-bound' | 'gpu-bound' | 'unknown'

export interface BottleneckReading {
  status: BottleneckStatus
  cpuScore: number | null
  gpuScore: number | null
  gap: number
  perfect: boolean
}

export function topPart(slot: SlotRecommendation) {
  return slot.recommendations.find((r) => r.rank === 1) ?? slot.recommendations[0]
}

// The PassMark spec the engine scores by (PerformanceScorer.ScoreCpu/ScoreGpu); without it the score is a heuristic guess.
export function passMarkSpec(category: string, purpose: string): 'BenchmarkScore' | 'SingleThreadScore' | null {
  if (category === 'Gpu') return 'BenchmarkScore'
  if (category !== 'Cpu') return null
  return purpose === 'Work' ? 'BenchmarkScore' : 'SingleThreadScore'
}

// Mirrors PerformanceScorer.TryBenchmarkScore: any numeric string counts, anything else falls back to the heuristic.
export function hasPassMark(component: ComponentDto, spec: string | null): boolean {
  const raw = spec && component.technicalSpecs[spec]?.trim()
  return !!raw && !Number.isNaN(Number(raw))
}

function topFor(result: RecommendationResult, category: string) {
  const slot = result.slots.find((s) => s.category.toLowerCase() === category.toLowerCase())
  return slot && topPart(slot)
}

// Gaming only: Work rates the CPU on multi-thread, which does not compare with the GPU score (#43).
export function readBottleneck(result: RecommendationResult, threshold: number): BottleneckReading | null {
  if (result.purpose !== 'Gaming') return null
  const cpu = topFor(result, 'Cpu')
  const gpu = topFor(result, 'Gpu')
  if (!cpu || !gpu) {
    return { status: 'unknown', cpuScore: cpu?.performanceScore ?? null, gpuScore: gpu?.performanceScore ?? null, gap: 0, perfect: false }
  }

  const cpuScore = cpu.performanceScore
  const gpuScore = gpu.performanceScore
  const gap = Math.abs(cpuScore - gpuScore)
  let status: BottleneckStatus = 'balanced'
  if (gap > threshold) {
    status = cpuScore > gpuScore ? 'gpu-bound' : 'cpu-bound'
  }
  // Praise only real PassMark ratios on both sides, never a heuristic guess.
  const perfect =
    status === 'balanced' &&
    gap <= threshold * PERFECT_SHARE &&
    hasPassMark(cpu.component, passMarkSpec('Cpu', result.purpose)) &&
    hasPassMark(gpu.component, passMarkSpec('Gpu', result.purpose))
  return { status, cpuScore, gpuScore, gap, perfect }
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

// A partial build can lack the GPU; "Not enough data" would hide that.
export function balanceLabel(reading: BottleneckReading): string {
  return reading.status === 'unknown' && reading.gpuScore === null && reading.cpuScore !== null
    ? 'No GPU in build'
    : STATUS_LABEL[reading.status]
}
