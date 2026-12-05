import { balancePosition } from '@/lib/bottleneck'
import { cn } from '@/lib/utils'

export function BalanceScale({ cpuScore, gpuScore, threshold }: { cpuScore: number; gpuScore: number; threshold: number }) {
  const pos = balancePosition(cpuScore, gpuScore, threshold)
  const gap = Math.abs(cpuScore - gpuScore)
  const inside = gap <= threshold
  return (
    <span className="mt-3 block w-full">
      <span aria-hidden className="block pt-5">
        <span className="relative block h-2 rounded-full bg-yellow-200">
          <span className="absolute inset-y-0 left-1/3 w-1/3 bg-good/50" />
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
        {inside && gap >= 0.8 * threshold && <b className="font-semibold text-fg"> · near the limit</b>}
      </span>
    </span>
  )
}
