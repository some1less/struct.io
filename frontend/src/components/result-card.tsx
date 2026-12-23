import type { CSSProperties, ReactNode } from 'react'
import './result.css'

// The frame shared by the result, the problem states and the skeleton.
export function ResultCard({ style, children }: { style?: CSSProperties; children: ReactNode }) {
  return (
    <section
      style={style}
      className="mx-auto w-[960px] overflow-hidden rounded-[20px] border border-line bg-surface text-sm leading-[1.5] text-fg shadow-[0_1px_2px_#1113180a,0_12px_32px_-16px_#11131829] [&_:focus-visible]:outline-2 [&_:focus-visible]:outline-offset-2 [&_:focus-visible]:outline-[var(--px-accent,#603d97)]"
    >
      {children}
    </section>
  )
}
