// Builds the plain-words "why this part" chip and tooltip from the engine's numeric facts; the API sends no text.
import type { BottleneckReading } from './bottleneck'
import { specList, specOf, type BuildRow, type FilledRow, type SlotCategory } from './build'
import { categoryLabel, topPart } from './format'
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
  const tip = bestTip(slot, result.purpose)
  return tip ? { label: `Best of ${slot.overallCount} in PassMark`, tip } : null
}

function bestTip(slot: SlotRecommendation, purpose: string): string | null {
  const top = topPart(slot)
  if (slot.isPinned || top?.scoreSource !== 'Benchmark' || slot.overallRank !== 1 || slot.overallCount <= 1) return null
  const n = slot.overallCount
  const what =
    slot.category === 'Gpu'
      ? `score of ${n} graphics cards`
      : purpose === 'Work'
        ? `multi-thread score of ${n} processors`
        : `single-thread score (weighted by core count) of ${n} processors`
  return `Highest PassMark ${what} that fit this build.`
}

// One sentence for the detail panel; null when the data proves nothing.
export function explainPart(row: FilledRow, rows: BuildRow[], result: RecommendationResult, reading: BottleneckReading | null): string | null {
  const { category, slot, top } = row
  if (slot.isPinned)
    return category === 'Gpu' ? 'You chose this card. The rest is built around it.' : `You chose this ${categoryLabel(category).toLowerCase()}.`

  const of = (c: SlotCategory, key: string) => specOf(rows, c, key)
  const same = (a: string | null, b: string | null) => a !== null && a === b

  switch (category) {
    case 'Psu': {
      const p = result.power
      return p && p.psuWatts >= p.requiredWatts
        ? `Gives ${Math.round(p.psuWatts)} W. The build needs about ${Math.round(p.requiredWatts)} W.`
        : null
    }
    case 'Cpu':
    case 'Gpu': {
      if (category === 'Cpu' && reading?.perfect) return 'A good match for the card. Neither holds the other back.'
      const best = bestTip(slot, result.purpose)
      if (best) return best
      const better = slot.overallRank - 1
      if (top.scoreSource === 'Benchmark' && better > 0 && better <= slot.overallCount / 4)
        return `Only ${better} of the ${slot.overallCount} ${category === 'Gpu' ? 'cards' : 'processors'} that fit this build ${better > 1 ? 'score' : 'scores'} higher in PassMark.`
      const ramType = of('Ram', 'Type')
      return category === 'Cpu' &&
        same(of('Cpu', 'Socket'), of('Motherboard', 'Socket')) &&
        ramType !== null &&
        specList(of('Cpu', 'MemoryType')).includes(ramType)
        ? 'Fits the motherboard and the memory.'
        : null
    }
    case 'Ram':
      return same(of('Ram', 'Type'), of('Motherboard', 'RamType')) ? `${of('Ram', 'Type')}, as the motherboard needs.` : null
    case 'Motherboard':
      return same(of('Motherboard', 'Socket'), of('Cpu', 'Socket')) && same(of('Motherboard', 'RamType'), of('Ram', 'Type'))
        ? 'Fits the processor and the memory.'
        : null
    case 'Cooler': {
      const socket = of('Cpu', 'Socket')
      return socket && specList(of('Cooler', 'CpuSockets')).includes(socket) ? `Supports the ${socket} socket.` : null
    }
    case 'Case': {
      const room = of('Case', 'MaxGpuLength')
      const card = of('Gpu', 'Length')
      return room && card && Number(room) >= Number(card) ? `Takes cards up to ${room} mm. Yours is ${card} mm.` : null
    }
    case 'Ssd':
      return null
  }
}
