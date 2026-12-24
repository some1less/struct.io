import type { stripFor } from '@/lib/strip'
import '@/pixel/pixel.css'

function Warning() {
  return (
    <svg viewBox="0 0 16 16" aria-hidden="true" className="-mr-[7px] h-[15px] w-[15px] flex-none">
      <path
        fill="currentColor"
        fillRule="evenodd"
        d="M6.7 1.7a1.5 1.5 0 0 1 2.6 0l6 10.9a1.5 1.5 0 0 1-1.3 2.2H2a1.5 1.5 0 0 1-1.3-2.2zM6.95 5.2h2.1l-.3 4.7h-1.5zM8 10.9a1.15 1.15 0 1 0 0 2.3 1.15 1.15 0 0 0 0-2.3z"
      />
    </svg>
  )
}

export function StatusStrip({ tone, items }: ReturnType<typeof stripFor>) {
  return (
    <div
      className={`status-strip px-strip px-strip-${tone} h-[34px] overflow-hidden text-[13px] leading-[34px] font-medium motion-reduce:h-auto motion-reduce:px-6 motion-reduce:py-[7px] motion-reduce:leading-5`}
    >
      <p className="sr-only">{items.map((item) => item.text).join('. ')}.</p>
      <div aria-hidden="true" className="strip-run flex">
        {[0, 1].map((copy) => (
          <span
            key={copy}
            className={`flex w-full flex-none items-center motion-reduce:flex-wrap ${copy ? 'motion-reduce:hidden' : ''}`}
          >
            {items.map((item) => (
              <span
                key={item.text}
                className="flex flex-[1_0_auto] items-center gap-3.5 pr-3.5 whitespace-nowrap after:mx-auto after:h-1.5 after:w-1.5 after:bg-current after:opacity-70 motion-reduce:whitespace-normal"
              >
                {item.warn && <Warning />}
                {item.text}
              </span>
            ))}
          </span>
        ))}
      </div>
    </div>
  )
}
