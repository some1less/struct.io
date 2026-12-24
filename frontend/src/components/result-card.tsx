import type { CSSProperties, ReactNode } from 'react'
import './result.css'

// The frame shared by the result, the problem states and the skeleton.
export function ResultCard({ style, children }: { style?: CSSProperties; children: ReactNode }) {
  return (
    <section
      style={style}
      className="card mx-auto w-[960px] overflow-hidden text-sm leading-[1.5] text-fg"
    >
      {children}
    </section>
  )
}
