import { filledRow, type BuildRow, type SlotCategory } from '@/lib/build'
import { categoryLabel, formatPln } from '@/lib/format'
import { PixelIcon } from '@/pixel/pixel-icon'

export function PartList({
  rows,
  selected,
  onSelect,
}: {
  rows: BuildRow[]
  selected: SlotCategory
  onSelect: (category: SlotCategory) => void
}) {
  return (
    <div className="border-r border-line">
      {!rows.some((row) => row.category === 'Gpu') && (
        <div className="flex min-h-[67px] items-center gap-3.5 border-b border-line py-2.5 pr-[18px] pl-6 text-faint">
          <span className="grid h-[46px] w-[52px] flex-none place-items-center rounded-lg bg-surface-2 text-[#b5bac6]">
            <PixelIcon name="Gpu" className="h-6 w-auto max-w-[38px]" />
          </span>
          <span className="min-w-0 flex-1">
            <span className="block text-xs">Graphics card</span>
            <span className="block leading-[1.3]">
              Not needed{filledRow(rows, 'Cpu') && '. The processor has its own graphics'}
            </span>
          </span>
          <span aria-hidden="true">—</span>
        </div>
      )}
      {rows.map((row) => {
        const on = row.category === selected
        const filled = 'top' in row ? row : null
        return (
          <button
            key={row.category}
            type="button"
            aria-pressed={on}
            onClick={() => onSelect(row.category)}
            className={`flex min-h-[67px] w-full cursor-pointer items-center gap-3.5 border-b border-line py-2.5 pr-[18px] pl-6 text-left last:border-b-0 focus-visible:-outline-offset-2! ${on ? 'bg-surface-2' : ''}`}
          >
            <span
              className={`grid h-[46px] w-[52px] flex-none place-items-center rounded-lg ${on ? 'bg-surface text-[var(--px-accent)]' : 'bg-surface-2 text-[#7b8294]'}`}
            >
              <PixelIcon name={row.category} className="h-6 w-auto max-w-[38px]" />
            </span>
            <span className="min-w-0 flex-1">
              <span className="text-xs text-faint">
                {categoryLabel(row.category)}{' '}
                {filled?.slot.isPinned && <span className="ml-[3px] font-medium text-[var(--px-accent)]">my part</span>}
              </span>
              <span className={`block leading-[1.3] font-medium ${filled ? '' : 'text-bad'}`}>
                {filled ? filled.top.component.name : 'Nothing fits'}
              </span>
            </span>
            <span className="whitespace-nowrap tabular-nums">
              {filled ? (
                formatPln(filled.top.component.price)
              ) : (
                <span aria-hidden="true" className="text-[17px]">
                  ⚠️
                </span>
              )}
            </span>
          </button>
        )
      })}
    </div>
  )
}
