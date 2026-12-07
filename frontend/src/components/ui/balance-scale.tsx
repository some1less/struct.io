import { balancePosition, PERFECT_SHARE, type BottleneckReading } from '@/lib/bottleneck'
import { cn } from '@/lib/utils'

// UI-only: the marker reads "near the limit" from this share of the threshold.
const NEAR_LIMIT_SHARE = 0.8

export function BalanceScale({ reading, threshold }: { reading: BottleneckReading; threshold: number }) {
  const { cpuScore, gpuScore, gap, perfect } = reading
  if (cpuScore == null || gpuScore == null) return null
  const pos = balancePosition(cpuScore, gpuScore, threshold)
  const inside = reading.status === 'balanced'
  const perfectLeft = balancePosition(0, threshold * PERFECT_SHARE, threshold)
  return (
    <span className="mt-3 block w-full">
      <span aria-hidden className="block pt-5">
        <span className="relative block h-2 rounded-full bg-yellow-200">
          <span className="absolute inset-y-0 left-1/3 w-1/3 bg-good/30" />
          <span
            className="absolute inset-y-0 bg-good/60"
            style={{ left: `${perfectLeft}%`, width: `${2 * (50 - perfectLeft)}%` }}
          />
          <span className="absolute bottom-full left-1/2 mb-1 -translate-x-1/2 whitespace-nowrap text-[10px] font-semibold text-good">
            balanced zone
          </span>
          <span
            className={cn(
              'absolute top-1/2 h-3.5 w-3.5 -translate-x-1/2 -translate-y-1/2 rounded-full ring-2 ring-surface',
              inside ? 'bg-good' : 'bg-yellow-500',
            )}
            style={{ left: `${pos}%` }}
          />
        </span>
        <span className="mt-1.5 flex justify-between text-[10px] text-muted">
          <span>Processor holds back</span>
          <span>Graphics card holds back</span>
        </span>
      </span>
      <span className="mt-1.5 block text-[11px] text-muted">
        Difference {Math.round(gap * 100)} % · balanced up to {Math.round(threshold * 100)} %
        {perfect && <b className="font-semibold text-good"> · perfect match</b>}
        {inside && gap >= NEAR_LIMIT_SHARE * threshold && <b className="font-semibold text-fg"> · near the limit</b>}
      </span>
    </span>
  )
}
