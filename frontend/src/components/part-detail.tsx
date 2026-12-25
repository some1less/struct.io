import { Cpu, ExternalLink, SlidersHorizontal } from 'lucide-react'
import { BalancePanel } from '@/components/balance-panel'
import type { BottleneckReading } from '@/lib/bottleneck'
import type { BuildRow } from '@/lib/build'
import { explainPart } from '@/lib/explain'
import { partFacts } from '@/lib/facts'
import { categoryLabel, formatPln, productUrl } from '@/lib/format'
import type { RecommendationResult } from '@/lib/types'
import { PixelIcon } from '@/pixel/pixel-icon'

const BUTTON =
  'result-button inline-flex cursor-pointer items-center gap-2 rounded-lg px-4 py-[9px] font-semibold whitespace-nowrap text-white hover:brightness-[1.08]'

export function PartDetail({
  row,
  rows,
  result,
  reading,
  threshold,
  onChangeBudget,
  onOpenParts,
}: {
  row: BuildRow
  rows: BuildRow[]
  result: RecommendationResult
  reading: BottleneckReading | null
  threshold: number
  onChangeBudget: () => void
  onOpenParts: () => void
}) {
  const panel = (
    <div className="px-panel grid h-[168px] flex-none place-items-center">
      <PixelIcon name={row.category} className="h-[84px] w-auto" />
    </div>
  )

  if (!('top' in row)) {
    const { label, Icon, onClick } = row.blocked
      ? { label: 'Open My parts', Icon: Cpu, onClick: onOpenParts }
      : { label: 'Change the budget', Icon: SlidersHorizontal, onClick: onChangeBudget }
    return (
      <div className="flex min-w-0 flex-col gap-4 p-6">
        {panel}
        <div>
          <h3 className="text-xl leading-[1.3] font-semibold">No {categoryLabel(row.category).toLowerCase()} yet</h3>
          <p className="text-muted">{row.missing}</p>
        </div>
        <div>
          <button type="button" onClick={onClick} className={BUTTON}>
            <Icon size={16} aria-hidden />
            {label}
          </button>
        </div>
      </div>
    )
  }

  const { component } = row.top
  const why = explainPart(row, rows, result, reading)
  const facts = partFacts(row, rows, result.power)
  const url = productUrl(component.sourceUrl)

  return (
    <div className="flex min-w-0 flex-col gap-4 p-6">
      {panel}
      <div>
        <h3 className="text-xl leading-[1.3] font-semibold">{component.name}</h3>
        {why && <p className="text-muted">{why}</p>}
      </div>
      {facts.length > 0 && (
        <div className="flex gap-9">
          {facts.map((fact) => (
            <div key={fact.label}>
              <b className="block text-lg leading-[1.3] font-semibold">{fact.value}</b>
              <span className="text-xs text-faint">{fact.label}</span>
            </div>
          ))}
        </div>
      )}
      <div className="flex items-center justify-between rounded-xl bg-surface-2 py-2.5 pr-3 pl-4">
        <b className="text-[26px] leading-none font-semibold tracking-[-0.02em] whitespace-nowrap tabular-nums">
          {formatPln(component.price)}
        </b>
        {url && (
          <a href={url} target="_blank" rel="noreferrer" className={BUTTON}>
            Open on x-kom
            <ExternalLink size={16} aria-hidden />
          </a>
        )}
      </div>
      {reading && (row.category === 'Cpu' || row.category === 'Gpu') && (
        <BalancePanel reading={reading} threshold={threshold} />
      )}
    </div>
  )
}
