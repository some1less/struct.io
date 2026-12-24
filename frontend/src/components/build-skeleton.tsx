import { ResultCard } from '@/components/result-card'
import { SLOT_ORDER } from '@/lib/build'
import '@/pixel/pixel.css'

const bone = 'result-bone block rounded-[3px] bg-[#e9ebf0]'
const NAME_WIDTHS = [230, 180, 240, 170, 160, 190, 210, 150]

export function BuildSkeleton() {
  return (
    <ResultCard>
      <div className="flex items-end justify-between gap-8 px-6 pt-6 pb-5">
        <div>
          <span className={`${bone} h-[30px] w-[150px]`} />
          <span className={`${bone} mt-2.5 h-3 w-[190px]`} />
        </div>
        <p role="status" className="text-muted">
          Building your PC…
        </p>
      </div>
      <span className={`${bone} h-[34px] rounded-none`} />
      <div aria-hidden="true" className="grid grid-cols-[420px_1fr]">
        <div className="border-r border-line">
          {SLOT_ORDER.map((category, i) => (
            <div key={category} className="flex min-h-[67px] items-center gap-3.5 border-b border-line py-2.5 pr-[18px] pl-6 last:border-b-0">
              <span className={`${bone} h-[46px] w-[52px]`} />
              <span>
                <span className={`${bone} h-2.5 w-20`} />
                <span className={`${bone} mt-2 h-3`} style={{ width: NAME_WIDTHS[i] }} />
              </span>
            </div>
          ))}
        </div>
        <div className="flex flex-col gap-4 p-6">
          <span className="px-panel h-[168px]" />
          <span className={`${bone} h-[22px] w-[300px]`} />
          <span className={`${bone} h-3 w-[220px]`} />
        </div>
      </div>
    </ResultCard>
  )
}
