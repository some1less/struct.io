import { filledRow, type BuildRow } from './build'
import { topPart } from './format'
import type { Purpose, RecommendationResult } from './types'

// Reads the engine's CPU<->GPU bottleneck term (BuildObjective / ObjectiveSettings):
//   gap = |cpuScore - gpuScore|, penalty applies once gap exceeds the configured threshold.
// The "perfect" band inside the balanced zone is a UI-only refinement; the engine has no such notion.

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

function topFor(result: RecommendationResult, category: string) {
  const slot = result.slots.find((s) => s.category.toLowerCase() === category.toLowerCase())
  return slot && topPart(slot)
}

export function readBottleneck(result: RecommendationResult, threshold: number, purposes: Purpose[]): BottleneckReading | null {
  if (!purposes.includes(result.purpose as Purpose)) return null
  const cpu = topFor(result, 'Cpu')
  const gpu = topFor(result, 'Gpu')
  if (!cpu || !gpu) {
    return { status: 'unknown', cpuScore: cpu?.performanceScore ?? null, gpuScore: gpu?.performanceScore ?? null, gap: 0, perfect: false }
  }

  // A pinned part PassMark does not know has no score, so there is no balance to judge.
  if (cpu.scoreSource === 'None' || gpu.scoreSource === 'None') return null

  const cpuScore = cpu.performanceScore
  const gpuScore = gpu.performanceScore
  const gap = Math.abs(cpuScore - gpuScore)
  let status: BottleneckStatus = 'balanced'
  if (gap > threshold) {
    status = cpuScore > gpuScore ? 'gpu-bound' : 'cpu-bound'
  }
  // Praise only real PassMark ratios on both sides, never a heuristic guess.
  const perfect =
    status === 'balanced' && gap <= threshold * PERFECT_SHARE && cpu.scoreSource === 'Benchmark' && gpu.scoreSource === 'Benchmark'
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

export type BalanceZone = 'cpu-weak' | 'balanced' | 'gpu-weak'
export interface BalanceVerdict {
  zone: BalanceZone
  title: string
  text: string
  cell: number // 0..32
}

const ZONE_CELLS: Record<BalanceZone, [number, number]> = { 'cpu-weak': [0, 10], balanced: [11, 21], 'gpu-weak': [22, 32] }

export function balanceVerdict({ status, cpuScore, gpuScore, gap, perfect }: BottleneckReading, threshold: number): BalanceVerdict | null {
  if (cpuScore === null || gpuScore === null) return null
  const zone: BalanceZone = status === 'cpu-bound' ? 'cpu-weak' : status === 'gpu-bound' ? 'gpu-weak' : 'balanced'
  const difference = cpuScore - gpuScore
  // The middle third of the 33 cells is the threshold; rounding must not move the marker out of its zone.
  const [first, last] = ZONE_CELLS[zone]
  const cell = clamp(Math.floor((0.5 + difference / (6 * threshold)) * 33), first, last)
  const verdict = (title: string, text: string): BalanceVerdict => ({ zone, title, text, cell })

  if (zone === 'cpu-weak')
    return verdict(
      'The processor is too weak for this card',
      'In games, the card will wait for the processor. You pay for speed that you will not get.',
    )
  if (zone === 'gpu-weak')
    return verdict(
      'The graphics card is too weak for this processor',
      'In games, the card will set the speed. The processor will wait for it.',
    )
  if (gap >= 0.8 * threshold)
    return verdict(
      'A match, but close to the limit',
      `The ${difference < 0 ? 'processor is weaker than the card' : 'card is weaker than the processor'}, but still in the balanced zone.`,
    )
  return verdict(
    'Processor and graphics card match',
    perfect
      ? 'Both are about equally strong.'
      : `The ${difference < 0 ? 'processor' : 'card'} is a little weaker, but neither part holds the other back much.`,
  )
}

// Why there is no verdict when PassMark does not know a part; null when it knows both.
export function balanceUnknownText(rows: BuildRow[]): string | null {
  const unscored = (category: 'Cpu' | 'Gpu') => filledRow(rows, category)?.top.scoreSource === 'None'
  const cpu = unscored('Cpu')
  const gpu = unscored('Gpu')
  if (cpu && gpu) return 'PassMark has no result for these two parts, so we cannot compare them.'
  if (cpu) return 'PassMark has no result for this processor, so we cannot compare it with the card.'
  if (gpu) return 'PassMark has no result for this card, so we cannot compare it with the processor.'
  return null
}
