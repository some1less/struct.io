import type { BottleneckReading } from './bottleneck'
import type { BuildRow } from './build'
import type { RecommendationResult } from './types'

export type StripTone = 'good' | 'warn' | 'bad' | 'unknown'

export function stripFor(
  result: RecommendationResult,
  rows: BuildRow[],
  reading: BottleneckReading | null,
): { tone: StripTone; items: { text: string; warn: boolean }[] } {
  const filled = rows.filter((r) => 'top' in r)
  const partial = filled.length < rows.length
  const status = reading?.status
  const weaker = status === 'cpu-bound' ? 'processor' : status === 'gpu-bound' ? 'graphics card' : null
  // A gap made for picked games is no fault: name the stronger part and do not warn.
  const weak = reading?.forGames ? null : weaker
  const unmetGames = partial ? 0 : result.unmetGames.length
  const unmetTasks = partial ? 0 : result.unmetTasks.length
  const unmet = unmetGames + unmetTasks
  const picked = result.games.length
  const count = (n: number, word: string) => `${n} ${word}${n > 1 ? 's' : ''}`

  const items = [
    { text: `${result.purpose} build`, warn: false },
    partial
      ? { text: `Not complete: ${filled.length} of ${rows.length} parts`, warn: true }
      : { text: `Complete: all ${rows.length} parts fit`, warn: false },
  ]
  if (status && !partial) {
    const text = weak
      ? `Not balanced: weak ${weak}`
      : weaker
        ? `Stronger ${weaker === 'processor' ? 'graphics card' : 'processor'}`
        : status === 'unknown'
          ? 'Balance unknown'
          : 'Balanced'
    items.push({ text, warn: weak !== null })
  }
  if (unmetGames) items.push({ text: `Below the minimum of ${count(unmetGames, 'game')}`, warn: true })
  if (unmetTasks) items.push({ text: `Below the minimum of ${count(unmetTasks, 'task')}`, warn: true })
  if (picked) items.push({ text: `${count(picked, 'game')} picked`, warn: false })
  const pinned = filled.filter((r) => r.slot.isPinned).length
  if (pinned) items.push({ text: `${pinned} of your parts used`, warn: false })

  const tone = partial ? 'bad' : weak || unmet ? 'warn' : status === 'unknown' ? 'unknown' : 'good'
  return { tone, items }
}
