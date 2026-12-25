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
}
export type BuildRow = FilledRow | MissingRow

export function buildRows(result: RecommendationResult): BuildRow[] {
  return SLOT_ORDER.flatMap((category): BuildRow[] => {
    const slot = result.slots.find((s) => slotOf(s.category) === category)
    const top = slot && topPart(slot)
    if (top) return [{ category, slot, top }]
    const failed = result.failedSlots.find((f) => slotOf(f.category) === category)
    // The API names the card nowhere when the build needs none.
    if (category === 'Gpu' && !slot && !failed) return []
    // The API names the slot by its enum value.
    const missing = failed?.reason.replace(new RegExp(`\\b${failed.category}\\b`), categoryLabel(failed.category).toLowerCase())
    return [{ category, missing: missing || 'The engine gave no reason.' }]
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
