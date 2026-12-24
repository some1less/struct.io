import { topPart } from './format'
import type { Purpose, RecommendationResult } from './types'

// Reads the engine's CPU<->GPU bottleneck term (BuildObjective / ObjectiveSettings):
//   gap = |cpuScore - gpuScore|, penalty applies once gap exceeds the configured threshold.
// The "perfect" band inside the balanced zone is a UI-only refinement; the engine has no such notion.

// A "perfect match" sits within this share of the threshold.
const PERFECT_SHARE = 1 / 3

export type BottleneckStatus = 'balanced' | 'cpu-bound' | 'gpu-bound' | 'unknown'

export interface BottleneckReading {
  status: BottleneckStatus
  cpuScore: number | null
  gpuScore: number | null
  gap: number
  perfect: boolean
  /** Built for picked games, with no processor or card of the user's own: a gap is then no fault. */
  forGames: boolean
}

function slotFor(result: RecommendationResult, category: string) {
  return result.slots.find((s) => s.category.toLowerCase() === category.toLowerCase())
}

export function readBottleneck(result: RecommendationResult, threshold: number, purposes: Purpose[]): BottleneckReading | null {
  if (!purposes.includes(result.purpose as Purpose)) return null
  const cpuSlot = slotFor(result, 'Cpu')
  const gpuSlot = slotFor(result, 'Gpu')
  const cpu = cpuSlot && topPart(cpuSlot)
  const gpu = gpuSlot && topPart(gpuSlot)
  if (!cpu || !gpu) return null
  const forGames = result.games.length > 0 && !cpuSlot.isPinned && !gpuSlot.isPinned
  // A pinned part PassMark does not know has no score, so there is no balance to judge.
  const scoreOf = (part: typeof cpu) => (part.scoreSource !== 'None' ? part.performanceScore : null)
  const cpuScore = scoreOf(cpu)
  const gpuScore = scoreOf(gpu)
  if (cpuScore === null || gpuScore === null) return { status: 'unknown', cpuScore, gpuScore, gap: 0, perfect: false, forGames }

  const gap = Math.abs(cpuScore - gpuScore)
  let status: BottleneckStatus = 'balanced'
  if (gap > threshold) {
    status = cpuScore > gpuScore ? 'gpu-bound' : 'cpu-bound'
  }
  // Praise only real PassMark ratios on both sides, never a heuristic guess.
  const perfect =
    status === 'balanced' && gap <= threshold * PERFECT_SHARE && cpu.scoreSource === 'Benchmark' && gpu.scoreSource === 'Benchmark'
  return { status, cpuScore, gpuScore, gap, perfect, forGames }
}

const clamp = (n: number, lo: number, hi: number) => Math.min(hi, Math.max(lo, n))

export type BalanceZone = 'cpu-weak' | 'balanced' | 'gpu-weak'
export interface BalanceVerdict {
  zone: BalanceZone
  title: string
  text: string
  cell: number | null // 0..32; null: no scale
}

const ZONE_CELLS: Record<BalanceZone, [number, number]> = { 'cpu-weak': [0, 10], balanced: [11, 21], 'gpu-weak': [22, 32] }

export function balanceVerdict({ status, cpuScore, gpuScore, gap, perfect, forGames }: BottleneckReading, threshold: number): BalanceVerdict | null {
  if (cpuScore === null || gpuScore === null) return null
  const zone: BalanceZone = status === 'cpu-bound' ? 'cpu-weak' : status === 'gpu-bound' ? 'gpu-weak' : 'balanced'
  const difference = cpuScore - gpuScore
  // The middle third of the 33 cells is the threshold; rounding must not move the marker out of its zone.
  const [first, last] = ZONE_CELLS[zone]
  const cell = clamp(Math.floor((0.5 + difference / (6 * threshold)) * 33), first, last)
  const verdict = (title: string, text: string): BalanceVerdict => ({ zone, title, text, cell })

  if (forGames && zone !== 'balanced')
    return {
      zone,
      title:
        zone === 'gpu-weak' ? 'The processor is stronger than the graphics card' : 'The graphics card is stronger than the processor',
      text: 'With games picked, we build for the games, not for an even balance.',
      cell: null,
    }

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
export function balanceUnknownText({ cpuScore, gpuScore }: BottleneckReading): string | null {
  const cpu = cpuScore === null
  const gpu = gpuScore === null
  if (cpu && gpu) return 'PassMark has no result for these two parts, so we cannot compare them.'
  if (cpu) return 'PassMark has no result for this processor, so we cannot compare it with the card.'
  if (gpu) return 'PassMark has no result for this card, so we cannot compare it with the processor.'
  return null
}
