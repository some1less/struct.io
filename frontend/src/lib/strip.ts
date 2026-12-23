import type { BottleneckReading } from './bottleneck'
import type { BuildRow } from './build'
import type { RecommendationResult } from './types'

export type StripTone = 'good' | 'warn' | 'bad' | 'unknown'

export function stripFor(
  result: RecommendationResult,
  rows: BuildRow[],
  reading: BottleneckReading | null,
  judgesBalance: boolean,
): { tone: StripTone; items: { text: string; warn: boolean }[] } {
  const filled = rows.filter((r) => 'top' in r)
  const partial = filled.length < rows.length
  // No reading although this purpose is judged: a part has no PassMark score.
  const status = judgesBalance ? (reading?.status ?? 'unknown') : null
  const weak = status === 'cpu-bound' ? 'processor' : status === 'gpu-bound' ? 'graphics card' : null

  const items = [
    { text: `${result.purpose} build`, warn: false },
    partial
      ? { text: `Not complete: ${filled.length} of ${rows.length} parts`, warn: true }
      : { text: `Complete: all ${rows.length} parts fit`, warn: false },
  ]
  if (status && !partial) {
    const text = weak ? `Not balanced: weak ${weak}` : status === 'unknown' ? 'Balance unknown' : 'Balanced'
    items.push({ text, warn: weak !== null })
  }
  const pinned = filled.filter((r) => r.slot.isPinned).length
  if (pinned) items.push({ text: `${pinned} of your parts used`, warn: false })

  const tone = partial ? 'bad' : weak ? 'warn' : status === 'unknown' ? 'unknown' : 'good'
  return { tone, items }
}
