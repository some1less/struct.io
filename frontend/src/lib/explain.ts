// Builds the plain-words "why this part" chip and tooltip from the engine's numeric facts; the API sends no text.
import { hasPassMark, passMarkSpec, topPart, type BottleneckReading } from './bottleneck'
import type { RecommendationResult, SlotRecommendation } from './types'

export interface Reason {
  label: string
  tip: string
}

export function explainSlot(slot: SlotRecommendation, result: RecommendationResult, reading: BottleneckReading | null): Reason | null {
  const p = result.power
  if (slot.category === 'Psu')
    return p && p.psuWatts >= p.requiredWatts && p.psuWatts <= 2 * p.requiredWatts
      ? { label: 'Enough power', tip: `Gives ${p.psuWatts} W. This build needs about ${p.requiredWatts} W.` }
      : null
  if (slot.category === 'Cpu' && reading?.perfect)
    return {
      label: 'Perfect match for the GPU',
      tip: `Processor and graphics card score almost the same in PassMark (difference ${Math.round(reading.gap * 100)} %). Neither holds the other back.`,
    }
  const spec = passMarkSpec(slot.category, result.purpose)
  const top = topPart(slot)
  if (!spec || !top || slot.overallRank !== 1 || slot.overallCount <= 1 || !hasPassMark(top.component, spec)) return null
  const n = slot.overallCount
  const what =
    slot.category === 'Gpu'
      ? `score of ${n} graphics cards`
      : `${spec === 'BenchmarkScore' ? 'multi' : 'single'}-thread score of ${n} processors`
  return { label: `Best of ${n} in PassMark`, tip: `Highest PassMark ${what} that fit this build.` }
}
