import type { GameOption } from './types'

export const fits = (game: GameOption, budget: number) => game.minBudget <= budget

// A game or a work task.
export function togglePick<T extends GameOption>(picked: T[], option: T): T[] {
  const rest = picked.filter((p) => p.id !== option.id)
  return rest.length < picked.length ? rest : [...picked, option]
}

// The closed list: the games in `first`, then the others, both in the order of `all` (popularity).
export function closedRows(all: GameOption[], first: GameOption[]): GameOption[] {
  const lead = new Set(first.map((g) => g.id))
  return [...all.filter((g) => lead.has(g.id)), ...all.filter((g) => !lead.has(g.id))].slice(0, 5)
}

export function byBudget(all: GameOption[], budget: number): { near: GameOption[]; far: GameOption[] } {
  const sorted = [...all].sort((a, b) => a.name.localeCompare(b.name))
  return { near: sorted.filter((g) => fits(g, budget)), far: sorted.filter((g) => !fits(g, budget)) }
}
