import { Cpu, RotateCw } from 'lucide-react'
import { ResultCard } from '@/components/result-card'

export function BuildProblem({
  kind,
  message,
  overBudget,
  onRetry,
  onOpenParts,
}: {
  kind: 'server' | 'rejected'
  message: string
  overBudget: boolean
  onRetry: () => void
  onOpenParts: () => void
}) {
  const down = kind === 'server'
  const Icon = down ? RotateCw : Cpu
  return (
    <ResultCard>
      <div role="alert" className="grid justify-items-center gap-1.5 px-6 py-12 text-center">
        <span aria-hidden="true" className="mb-2.5 text-[52px] leading-[1.2]">
          {down ? '🔌' : '🧩'}
        </span>
        <h3 className="text-xl font-semibold">
          {down ? 'The server does not answer' : overBudget ? 'Your parts cost more than the budget' : 'Your parts do not fit together'}
        </h3>
        <p className="max-w-[52ch] text-muted">
          {down ? 'Your budget and parts are still here. Check the connection and try again.' : message}
        </p>
        <button
          type="button"
          onClick={down ? onRetry : onOpenParts}
          className="result-button mt-4 inline-flex cursor-pointer items-center gap-2 rounded-lg px-[18px] py-[9px] font-semibold text-white hover:brightness-[1.08]"
        >
          <Icon size={16} aria-hidden />
          {down ? 'Try again' : 'Open My parts'}
        </button>
      </div>
    </ResultCard>
  )
}
