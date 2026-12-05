import type { ComponentDto } from './types'

// HDD and SSD fill the same build slot, so one pin per slot means one of the two.
export const slotOf = (category: string): string => (category === 'Hdd' ? 'Ssd' : category)

export function pinPart(pins: ComponentDto[], part: ComponentDto): ComponentDto[] {
  return [...pins.filter((p) => slotOf(p.category) !== slotOf(part.category)), part]
}

export const unpinPart = (pins: ComponentDto[], id: number): ComponentDto[] => pins.filter((p) => p.id !== id)

export function searchParts(parts: ComponentDto[], query: string, limit = 8): ComponentDto[] {
  const words = query.toLowerCase().split(/\s+/).filter(Boolean)
  if (words.length === 0) return []
  return parts
    .filter((p) => {
      const hay = `${p.name} ${p.brand} ${p.category}`.toLowerCase()
      return words.every((w) => hay.includes(w))
    })
    .slice(0, limit)
}
