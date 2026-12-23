import { useEffect, useState } from 'react'
import { Reveal } from '@/components/ui/reveal'
import { balanceUnknownText, balanceVerdict, type BalanceZone, type BottleneckReading } from '@/lib/bottleneck'
import type { BuildRow } from '@/lib/build'

const LABELS: [BalanceZone, string, string][] = [
  ['cpu-weak', 'Processor too weak', ''],
  ['balanced', 'Balanced', 'text-center'],
  ['gpu-weak', 'Graphics card too weak', 'text-right'],
]

const zoneOf = (cell: number): BalanceZone => (cell < 11 ? 'cpu-weak' : cell > 21 ? 'gpu-weak' : 'balanced')

// Green is strongest in the middle, yellow turns orange towards the ends; zones without the marker stay pale.
function shade(cell: number, marked: BalanceZone) {
  const zone = zoneOf(cell)
  const k = zone === marked ? 1 : 0.3
  const fromMiddle = Math.abs(cell - 16)
  if (zone === 'balanced') return `color-mix(in srgb, #23966b ${k * (38 + 62 * (1 - fromMiddle / 5))}%, #fff)`
  const t = (fromMiddle - 6) / 10
  return `color-mix(in srgb, color-mix(in srgb, #ee7f1b ${t * 100}%, #f8cf52) ${k * (60 + 40 * t)}%, #fff)`
}

export function BalancePanel({ rows, reading, threshold }: { rows: BuildRow[]; reading: BottleneckReading | null; threshold: number }) {
  const [open, setOpen] = useState(false)

  useEffect(() => {
    if (!open) return
    const close = (e: KeyboardEvent) => e.key === 'Escape' && setOpen(false)
    addEventListener('keydown', close)
    return () => removeEventListener('keydown', close)
  }, [open])

  const unknown = balanceUnknownText(rows)
  const verdict = !unknown && reading ? balanceVerdict(reading, threshold) : null
  if (!unknown && !verdict) return null

  const scores =
    reading && reading.cpuScore !== null && reading.gpuScore !== null
      ? ` Here: processor ${Math.round(reading.cpuScore * 100)}, card ${Math.round(reading.gpuScore * 100)}.`
      : ''

  return (
    <div className="border-t border-line pt-4">
      <div className="flex items-center gap-2">
        <b className="font-semibold">{verdict?.title ?? 'Balance unknown'}</b>
        <button
          type="button"
          aria-label="How we judge balance"
          aria-expanded={open}
          onClick={() => setOpen(!open)}
          className="h-5 w-5 flex-none cursor-pointer rounded-full bg-[#e3e6ec] text-center text-xs leading-5 font-semibold text-[#3d4452] hover:bg-[var(--px-accent)] hover:text-white aria-expanded:bg-[var(--px-accent)] aria-expanded:text-white"
        >
          i
        </button>
      </div>
      <Reveal open={open}>
        <div className="pt-2 pb-1">
          <p className="rounded-[10px] bg-[#f3f4f7] px-3.5 py-2.5 text-[13px]">
            PassMark tests give each part 0 to 100 points. 100 is a top model. For the processor, the speed of one core counts, and very
            few cores lower the points. A difference of up to {Math.round(threshold * 100)} points is balanced. If it is more, the part
            with fewer points is too weak.{scores}
          </p>
        </div>
      </Reveal>
      <p className={`mt-0.5 text-muted ${verdict ? 'mb-3' : ''}`}>{verdict?.text ?? unknown}</p>
      {verdict && (
        <>
          <div aria-hidden="true" className="grid h-5 grid-cols-[repeat(33,1fr)] items-center gap-0.5">
            {Array.from({ length: 33 }, (_, i) =>
              i === verdict.cell ? (
                <i key={i} className="relative h-5 bg-fg shadow-[0_0_0_2px_#fff]" />
              ) : (
                <i key={i} className={zoneOf(i) === verdict.zone ? 'h-3' : 'h-2'} style={{ background: shade(i, verdict.zone) }} />
              ),
            )}
          </div>
          <div className="mt-1.5 grid grid-cols-3 text-xs text-faint">
            {LABELS.map(([zone, label, align]) => (
              <span key={zone} className={`${align} ${zone === verdict.zone ? 'font-semibold text-fg' : ''}`}>
                {label}
              </span>
            ))}
          </div>
        </>
      )}
    </div>
  )
}
