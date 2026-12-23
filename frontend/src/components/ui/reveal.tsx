import type { ReactNode } from 'react'
import { cn } from '@/lib/utils'

export function Reveal({ open, children }: { open: boolean; children: ReactNode }) {
  return (
    <div
      inert={!open}
      className={cn(
        'grid transition-[grid-template-rows,visibility] duration-[460ms] ease-[cubic-bezier(.32,.72,0,1)]',
        open ? 'visible grid-rows-[1fr]' : 'invisible grid-rows-[0fr]',
      )}
    >
      <div className="min-h-0 overflow-hidden">{children}</div>
    </div>
  )
}
