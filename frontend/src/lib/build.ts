import { categoryLabel, topPart } from './format'
import { slotOf } from './pins'
import type { RankedComponent, RecommendationResult, SlotRecommendation } from './types'

export const SLOT_ORDER = ['Gpu', 'Cpu', 'Ram', 'Ssd', 'Motherboard', 'Cooler', 'Psu', 'Case'] as const
export type SlotCategory = (typeof SLOT_ORDER)[number]

export interface FilledRow {
  category: SlotCategory
  slot: SlotRecommendation
  top: RankedComponent
}
export interface MissingRow {
  category: SlotCategory
  missing: string
  /** The user's own parts rule the slot out, so no budget helps. */
  blocked: boolean
}
export type BuildRow = FilledRow | MissingRow

// Between a processor and a board alone, the only rule is the socket.
function socketReason(result: RecommendationResult, causes: number[]): string | null {
  const slot = result.slots.find((s) => s.category === 'Cpu')
  const cpu = slot && topPart(slot)?.component
  const socket = cpu?.technicalSpecs.Socket
  return socket && socket !== '0' && causes.length === 1 && causes[0] === cpu.id
    ? `No motherboard in the catalog has the ${socket} socket. Your processor needs it.`
    : null
}

export function buildRows(result: RecommendationResult): BuildRow[] {
  return SLOT_ORDER.flatMap((category): BuildRow[] => {
    const slot = result.slots.find((s) => slotOf(s.category) === category)
    const top = slot && topPart(slot)
    if (top) return [{ category, slot, top }]
    const failed = result.failedSlots.find((f) => slotOf(f.category) === category)
    // The API names the card nowhere when the build needs none.
    if (category === 'Gpu' && !slot && !failed) return []
    // The API names the slot by its enum value.
    const causes = failed?.blockedByIds ?? []
    const missing =
      (category === 'Motherboard' && socketReason(result, causes)) ||
      failed?.reason.replace(new RegExp(`\\b${failed.category}\\b`), categoryLabel(failed.category).toLowerCase())
    return [{ category, missing: missing || 'The engine gave no reason.', blocked: causes.length > 0 }]
  })
}

export function filledRow(rows: BuildRow[], category: SlotCategory): FilledRow | undefined {
  return rows.find((r): r is FilledRow => r.category === category && 'top' in r)
}

// The importer can leave "0" for an unknown value.
export function specOf(rows: BuildRow[], category: SlotCategory, key: string): string | null {
  const value = filledRow(rows, category)?.top.component.technicalSpecs[key]
  return value && value !== '0' ? value : null
}

export const specList = (value: string | null): string[] => value?.split(',').map((v) => v.trim()) ?? []
