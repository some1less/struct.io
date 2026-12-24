import type { GameOption } from './types'

export const fits = (game: GameOption, budget: number) => game.minBudget <= budget

export function toggleGame(picked: GameOption[], game: GameOption): GameOption[] {
  const rest = picked.filter((g) => g.id !== game.id)
  return rest.length < picked.length ? rest : [...picked, game]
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
