// Display helpers: PLN money, product links, category names and order.
import type { SlotRecommendation } from './types'

const plnFmt = (digits: number) =>
  new Intl.NumberFormat('pl-PL', { style: 'currency', currency: 'PLN', useGrouping: 'always', minimumFractionDigits: digits, maximumFractionDigits: digits })
const plnWhole = plnFmt(0)
const plnGrosze = plnFmt(2)

// Whole amounts show no grosze, so row prices and a total of 8903.5 still add up on screen.
export function formatPln(value: number): string {
  const rounded = Math.round(value * 100) / 100
  return (Number.isInteger(rounded) ? plnWhole : plnGrosze).format(rounded)
}

export function topPart(slot: SlotRecommendation) {
  return slot.recommendations.find((r) => r.rank === 1) ?? slot.recommendations[0]
}

// Rendered as a link, so anything but https (e.g. a javascript: URL in a hand-edited catalog) is dropped.
export function productUrl(url?: string | null): string | null {
  return url?.startsWith('https://') ? url : null
}

// Canonical fill order used by the engine (GPU-first for gaming, etc.).
const CATEGORY_ORDER = [
  'Cpu',
  'Gpu',
  'Motherboard',
  'Ram',
  'Ssd',
  'Hdd',
  'Psu',
  'Case',
  'Cooler',
]

const CATEGORY_LABEL: Record<string, string> = {
  Cpu: 'Processor',
  Gpu: 'Graphics card',
  Motherboard: 'Motherboard',
  Ram: 'Memory',
  Ssd: 'Drive',
  Hdd: 'Drive',
  Psu: 'Power supply',
  Case: 'Case',
  Cooler: 'Cooler',
}

export function categoryLabel(category: string): string {
  return CATEGORY_LABEL[category] ?? category
}

export function sortByCategory(category: string): number {
  const i = CATEGORY_ORDER.indexOf(category)
  return i === -1 ? 999 : i
}
