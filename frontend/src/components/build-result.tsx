import { useState } from 'react'
import { PartDetail } from '@/components/part-detail'
import { PartList } from '@/components/part-list'
import { ResultCard } from '@/components/result-card'
import { StatusStrip } from '@/components/status-strip'
import { readBottleneck } from '@/lib/bottleneck'
import { buildRows, SLOT_ORDER, type SlotCategory } from '@/lib/build'
import { categoryLabel, formatPln } from '@/lib/format'
import { stripFor } from '@/lib/strip'
import type { AppConfig, RecommendationResult } from '@/lib/types'
import { purposeStyle, type PixelPurpose } from '@/pixel/palette'

const listWords = (words: string[]) => (words.length > 1 ? `${words.slice(0, -1).join(', ')} and ${words.at(-1)}` : words[0])

export function BuildResult({
  result,
  purpose,
  config,
  onChangeBudget,
  onOpenParts,
}: {
  result: RecommendationResult
  purpose: PixelPurpose
  config: AppConfig
  onChangeBudget: () => void
  onOpenParts: () => void
}) {
  const [selected, setSelected] = useState<SlotCategory>('Gpu')
  const rows = buildRows(result)
  const reading = readBottleneck(result, config.bottleneckThreshold, config.bottleneckPurposes)
  const missing = rows.flatMap((row) => ('top' in row ? [] : [`no ${categoryLabel(row.category).toLowerCase()}`]))
  const partial = missing.length > 0
  // A build without a card has no card row to show.
  const shown = rows.some((row) => row.category === selected) ? selected : 'Cpu'
  // Games go with Gaming and tasks with Work, so one of the two lists is empty.
  const byTasks = result.unmetTasks.length > 0
  const picks = byTasks ? config.tasks : config.games
  const unmet = (byTasks ? result.unmetTasks : result.unmetGames).map((id) => picks.find((p) => p.id === id)?.name ?? id)

  return (
    <ResultCard style={purposeStyle(purpose)}>
      <div className="flex items-end justify-between gap-8 px-6 pt-6 pb-5">
        <div className="tabular-nums">
          <b className="block text-[30px] leading-[1.15] font-semibold tracking-[-0.02em]">{formatPln(result.actualTotalPrice)}</b>
          <span className="text-[13px] text-muted">
            {formatPln(Math.max(0, result.totalBudget - result.actualTotalPrice))} left from {formatPln(result.totalBudget)}
          </span>
        </div>
        <p
          role="status"
          className={`max-w-[48ch] text-right text-balance ${partial ? 'font-medium text-bad' : unmet.length ? 'font-medium text-warn' : 'text-muted'}`}
        >
          {partial
            ? `${rows.length - missing.length} of ${rows.length} parts. There is ${listWords(missing)}.`
            : unmet.length
              ? `Complete ${result.purpose.toLowerCase()} build, but below the minimum of ${unmet.length > 2 ? `${unmet.length} of your ${byTasks ? 'tasks' : 'games'}` : listWords(unmet)}.`
              : `Complete ${result.purpose.toLowerCase()} build. All ${rows.length === SLOT_ORDER.length ? 'eight' : 'seven'} parts fit together.`}
        </p>
      </div>
      <StatusStrip {...stripFor(result, rows, reading)} />
      <div className="grid grid-cols-[420px_1fr]">
        <PartList rows={rows} selected={shown} onSelect={setSelected} />
        <PartDetail
          key={shown}
          row={rows.find((row) => row.category === shown)!}
          rows={rows}
          result={result}
          reading={reading}
          threshold={config.bottleneckThreshold}
          onChangeBudget={onChangeBudget}
          onOpenParts={onOpenParts}
        />
      </div>
    </ResultCard>
  )
}
