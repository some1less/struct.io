// The plain-words "why this part" sentence, from the engine's numeric facts; the API sends no text.
import type { BottleneckReading } from './bottleneck'
import { specList, specOf, type BuildRow, type FilledRow, type SlotCategory } from './build'
import { categoryLabel, topPart } from './format'
import type { RecommendationResult, SlotRecommendation } from './types'

function bestTip(slot: SlotRecommendation, { purpose, tasks }: RecommendationResult): string | null {
  const top = topPart(slot)
  if (slot.isPinned || top?.scoreSource !== 'Benchmark' || slot.overallRank !== 1 || slot.overallCount <= 1) return null
  const n = slot.overallCount
  // Tasks rank by different scores, and the answer says "Work" for all of them.
  const score = tasks.length ? 'score' : purpose === 'Work' ? 'multi-thread score' : 'single-thread score (weighted by core count)'
  const what = slot.category === 'Gpu' ? `score of ${n} graphics cards` : `${score} of ${n} processors`
  return `Highest PassMark ${what} that fit this build.`
}

// One sentence for the detail panel; null when the data proves nothing.
export function explainPart(row: FilledRow, rows: BuildRow[], result: RecommendationResult, reading: BottleneckReading | null): string | null {
  const { category, slot, top } = row
  if (category === 'Cpu' && !rows.some((r) => r.category === 'Gpu'))
    return 'It has its own graphics, so the build needs no graphics card.'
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
      const best = bestTip(slot, result)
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
