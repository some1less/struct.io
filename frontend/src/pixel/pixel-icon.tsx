import { cells } from './cells'
import { ICONS, type PixelIconName } from './icons'
import './pixel.css'

export function PixelIcon({ name, className }: { name: PixelIconName; className?: string }) {
  const rows = ICONS[name]
  const width = Math.max(...rows.map((row) => row.length))
  return (
    <svg className={className ? `px-icon ${className}` : 'px-icon'} viewBox={`0 0 ${width} ${rows.length}`} aria-hidden="true">
      <path d={cells(rows).map(([x, y]) => `M${x} ${y}h1v1h-1z`).join('')} />
    </svg>
  )
}
