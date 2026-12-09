// Builds the plain-words "why this part" chip and tooltip from the engine's numeric facts; the API sends no text.
import type { BottleneckReading } from './bottleneck'
import { topPart } from './format'
import type { RecommendationResult, SlotRecommendation } from './types'

// The engine oversizes PSUs (#43); past this multiple "Enough power" would praise that. Drop once the engine is fixed.
const PSU_OVERSIZE_LIMIT = 2

export interface Reason {
  label: string
  tip: string
}

export function explainSlot(slot: SlotRecommendation, result: RecommendationResult, reading: BottleneckReading | null): Reason | null {
  const p = result.power
  if (slot.category === 'Psu')
    return p && p.psuWatts >= p.requiredWatts && p.psuWatts <= PSU_OVERSIZE_LIMIT * p.requiredWatts
      ? { label: 'Enough power', tip: `Gives ${p.psuWatts} W. This build needs about ${p.requiredWatts} W.` }
      : null
  if (slot.category === 'Cpu' && reading?.perfect)
    return {
      label: 'Perfect match for the GPU',
      tip: `Processor and graphics card score almost the same in PassMark (difference ${Math.round(reading.gap * 100)} %). Neither holds the other back.`,
    }
  const top = topPart(slot)
  if (slot.isPinned || top?.scoreSource !== 'Benchmark' || slot.overallRank !== 1 || slot.overallCount <= 1) return null
  const n = slot.overallCount
  const what =
    slot.category === 'Gpu'
      ? `score of ${n} graphics cards`
      : result.purpose === 'Work'
        ? `multi-thread score of ${n} processors`
        : `single-thread score (weighted by core count) of ${n} processors`
  return { label: `Best of ${n} in PassMark`, tip: `Highest PassMark ${what} that fit this build.` }
}
