import { Cpu, RotateCw, SlidersHorizontal } from 'lucide-react'
import { ResultCard } from '@/components/result-card'

export function BuildProblem({
  kind,
  message,
  overBudget,
  hasParts,
  onRetry,
  onOpenParts,
  onChangeBudget,
}: {
  kind: 'server' | 'rejected'
  message: string
  overBudget: boolean
  hasParts: boolean
  onRetry: () => void
  onOpenParts: () => void
  onChangeBudget: () => void
}) {
  const down = kind === 'server'
  const parts = { label: 'Open My parts', Icon: Cpu, onClick: onOpenParts }
  const { title, label, Icon, onClick } = down
    ? { title: 'The server does not answer', label: 'Try again', Icon: RotateCw, onClick: onRetry }
    : overBudget
      ? { title: 'Your parts cost more than the budget', ...parts }
      : hasParts
        ? { title: 'Your parts do not fit together', ...parts }
        : { title: 'We cannot build this', label: 'Change the budget', Icon: SlidersHorizontal, onClick: onChangeBudget }
  return (
    <ResultCard>
      <div role="alert" className="grid justify-items-center gap-1.5 px-6 py-12 text-center">
        <span aria-hidden="true" className="mb-2.5 text-[52px] leading-[1.2]">
          {down ? '🔌' : '🧩'}
        </span>
        <h3 className="text-xl font-semibold">{title}</h3>
        <p className="max-w-[52ch] text-muted">
          {down ? 'Your budget and parts are still here. Check the connection and try again.' : message}
        </p>
        <button
          type="button"
          onClick={onClick}
          className="result-button mt-4 inline-flex cursor-pointer items-center gap-2 rounded-lg px-[18px] py-[9px] font-semibold text-white hover:brightness-[1.08]"
        >
          <Icon size={16} aria-hidden />
          {label}
        </button>
      </div>
    </ResultCard>
  )
}
