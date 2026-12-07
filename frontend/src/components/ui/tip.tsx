import { useId, useState, type ReactNode } from 'react'
import { cn } from '@/lib/utils'

// Shown below the chip so the card's top edge never clips it. Esc hides it until the pointer or focus leaves (WCAG 1.4.13).
export function Tip({ tip, className, children }: { tip: ReactNode; className?: string; children: ReactNode }) {
  const id = useId()
  const [dismissed, setDismissed] = useState(false)
  return (
    <span
      className="group relative inline-block"
      onKeyDown={(e) => e.key === 'Escape' && setDismissed(true)}
      onMouseLeave={() => setDismissed(false)}
      onBlur={() => setDismissed(false)}
    >
      <span tabIndex={0} aria-describedby={id} className={cn('chip', className)}>
        {children}
      </span>
      <span
        id={id}
        role="tooltip"
        className={cn(
          'absolute top-full left-0 z-10 mt-1.5 pointer-events-none invisible w-max max-w-64 translate-y-1 rounded-lg border border-line bg-surface px-3 py-2 text-xs leading-snug font-normal text-fg opacity-0 shadow-lg transition-[opacity,transform,visibility] duration-150 ease-out motion-reduce:translate-y-0 motion-reduce:transition-none',
          !dismissed &&
            'group-focus-within:pointer-events-auto group-focus-within:visible group-focus-within:translate-y-0 group-focus-within:opacity-100 group-hover:pointer-events-auto group-hover:visible group-hover:translate-y-0 group-hover:opacity-100',
        )}
      >
        {tip}
      </span>
    </span>
  )
}
