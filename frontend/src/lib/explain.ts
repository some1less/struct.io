// Builds the plain-words "why this part" chip and tooltip from the engine's numeric facts; the API sends no text.
import { categoryLabel, formatPln } from './format'
import type { RecommendationResult, SlotRecommendation } from './types'

export interface Reason {
  label: string
  tip: string
  tone: 'good' | 'neutral' | 'warn'
}

// Keeps acronyms: "CPU Cooler" → "CPU cooler".
const noun = (category: string) =>
  categoryLabel(category).replace(/\b[A-Z][a-z]+\b/g, (w) => w.toLowerCase())

// Names what "best" is measured by: PassMark for CPU and GPU, the engine's spec rating for the rest.
const MEASURE: Record<string, string> = {
  Cpu: 'this one scores highest in the PassMark speed test',
  Gpu: 'this one scores highest in the PassMark speed test',
  default: 'this one has the best specs in our rating',
}

export function explainSlot(slot: SlotRecommendation, result: RecommendationResult): Reason | null {
  const p = result.power
  if (slot.category === 'Psu' && p && p.psuWatts >= p.requiredWatts)
    return {
      label: 'Enough power',
      tip: `Gives ${p.psuWatts} W. This build needs about ${p.requiredWatts} W.`,
      tone: 'good',
    }
  const count = slot.overallCount
  if (slot.overallRank === 1 && count != null && count > 1)
    return {
      label: `Best of ${count}`,
      tip: `Out of ${count} ${noun(slot.category)} options that fit this build, ${MEASURE[slot.category] ?? MEASURE.default}.`,
      tone: 'good',
    }
  const price = slot.recommendations.find((r) => r.rank === 1)?.component.price
  const saved = slot.bestCompatiblePrice != null && price != null ? Math.round(slot.bestCompatiblePrice - price) : 0
  if (SAVES.has(slot.category) && saved > 0) {
    const biggest = result.slots.reduce((a, b) => (b.priceShare > a.priceShare ? b : a))
    const rest =
      biggest.category === slot.category
        ? 'This part already gets the largest share of the budget.'
        : `The money went to the rest of the build. The ${noun(biggest.category)} gets the largest share.`
    return {
      label: `Saves ${formatPln(saved)}`,
      tip: `The strongest ${noun(slot.category)} that fits costs ${formatPln(saved)} more. ${rest}`,
      tone: 'good',
    }
  }
  return null
}

// The parts people compare by speed; for the rest a cheaper pick is not news.
const SAVES = new Set(['Cpu', 'Gpu', 'Ram', 'Ssd'])
