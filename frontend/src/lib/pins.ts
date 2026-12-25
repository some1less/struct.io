import { sortByCategory } from './format'
import type { ComponentDto } from './types'

// HDD and SSD fill the same build slot, so one pin per slot means one of the two.
export const slotOf = (category: string): string => (category === 'Hdd' ? 'Ssd' : category)

export function pinPart(pins: ComponentDto[], part: ComponentDto): ComponentDto[] {
  return [...pins.filter((p) => slotOf(p.category) !== slotOf(part.category)), part]
}

export const unpinPart = (pins: ComponentDto[], id: number): ComponentDto[] => pins.filter((p) => p.id !== id)

export const pinsTotal = (pins: ComponentDto[]): number => pins.reduce((sum, p) => sum + p.price, 0)

const CATEGORY_WORDS: Record<string, string> = {
  Cpu: 'procesor',
  Gpu: 'karta graficzna',
  Motherboard: 'plyta glowna',
  Ram: 'pamiec ram',
  Ssd: 'dysk',
  Hdd: 'dysk',
  Psu: 'zasilacz',
  Case: 'obudowa',
  Cooler: 'chlodzenie',
}

// Lower-case, no diacritics (ł has no decomposition), punctuation such as "™" or "-" becomes a space.
const normalize = (s: string): string =>
  s
    .toLowerCase()
    .replace(/ł/g, 'l')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/[^a-z0-9]+/g, ' ')
    .trim()

// True when a and b differ by at most one inserted, deleted or substituted character.
function withinOneEdit(a: string, b: string): boolean {
  if (Math.abs(a.length - b.length) > 1) return false
  let i = 0
  while (i < a.length && i < b.length && a[i] === b[i]) i++
  if (a.length === b.length) return a.slice(i + 1) === b.slice(i + 1)
  const [short, long] = a.length < b.length ? [a, b] : [b, a]
  return short.slice(i) === long.slice(i + 1)
}

const TYPO_MIN_LENGTH = 4

// 0 = whole query inside the name, 1 = every word found, 2 = found only with a typo, null = no match.
function relevance(part: ComponentDto, query: string, words: string[]): number | null {
  const name = normalize(part.name)
  const hay = normalize(
    `${part.name} ${part.brand} ${part.category} ${CATEGORY_WORDS[part.category] ?? ''} ${part.technicalSpecs?.Chipset ?? ''}`,
  )
  const tokens = hay.split(' ')
  let typo = false
  for (const w of words) {
    if (hay.includes(w)) continue
    if (w.length >= TYPO_MIN_LENGTH && tokens.some((t) => t.length >= TYPO_MIN_LENGTH && withinOneEdit(w, t))) {
      typo = true
      continue
    }
    return null
  }
  if (typo) return 2
  return name.includes(query) ? 0 : 1
}

export interface PartSearch {
  results: ComponentDto[]
  total: number
}

// The best `limit` matches by relevance, then grouped by category for display.
export function searchParts(parts: ComponentDto[], rawQuery: string, limit = 8): PartSearch {
  const query = normalize(rawQuery)
  const words = query.split(' ').filter(Boolean)
  if (words.length === 0) return { results: [], total: 0 }
  const matches = parts
    .map((part, index) => ({ part, index, rank: relevance(part, query, words) }))
    .filter((m): m is { part: ComponentDto; index: number; rank: number } => m.rank !== null)
    .sort((a, b) => a.rank - b.rank || a.index - b.index)
  const results = matches
    .slice(0, limit)
    .map((m) => m.part)
    .sort((a, b) => sortByCategory(a.category) - sortByCategory(b.category))
  return { results, total: matches.length }
}

const PINS_KEY = 'struct.pins'

const isPart = (v: unknown): v is ComponentDto => {
  const p = v as ComponentDto
  return (
    !!p &&
    typeof p.id === 'number' &&
    typeof p.name === 'string' &&
    typeof p.category === 'string' &&
    typeof p.price === 'number'
  )
}

// A reseed can drop an id or give it to another part, so a saved pin stays only under the same name, with today's price.
// If the API is down the pins stay as they are; the build reports the error.
export async function refreshPins(
  saved: ComponentDto[],
  fetchPart: (id: number) => Promise<ComponentDto | null>,
): Promise<ComponentDto[]> {
  const fresh = await Promise.all(saved.map((p) => fetchPart(p.id))).catch(() => null)
  if (!fresh) return saved
  return fresh.filter((f, i): f is ComponentDto => f?.name === saved[i].name)
}

// Storage is read inside try: a blocked localStorage throws on access.
export function loadPins(storage?: Pick<Storage, 'getItem'>): ComponentDto[] {
  try {
    const parsed: unknown = JSON.parse((storage ?? localStorage).getItem(PINS_KEY) ?? '[]')
    return Array.isArray(parsed) ? parsed.filter(isPart).reduce<ComponentDto[]>((pins, p) => pinPart(pins, p), []) : []
  } catch {
    return []
  }
}

export function savePins(pins: ComponentDto[], storage?: Pick<Storage, 'setItem'>): void {
  try {
    ;(storage ?? localStorage).setItem(PINS_KEY, JSON.stringify(pins))
  } catch {
    // private mode or full storage: pins just stay per session
  }
}
