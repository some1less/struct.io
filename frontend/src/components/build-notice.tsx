import { cn } from '@/lib/utils'

/** The line under the form. It keeps its height, so nothing below moves. */
export function BuildNotice({ changed, dropped, onUndo }: { changed: string | null; dropped: number; onUndo: () => void }) {
  const removed =
    dropped === 1
      ? '1 saved part is no longer in the catalog. We removed it from My parts.'
      : dropped > 1
        ? `${dropped} saved parts are no longer in the catalog. We removed them from My parts.`
        : null
  const message = changed ?? removed
  return (
    <div
      className={cn(
        'flex h-[60px] items-center justify-center gap-3 text-[13px] text-muted transition-[opacity,translate,visibility] duration-300',
        message ? 'visible opacity-100' : 'invisible -translate-y-1.5 opacity-0',
      )}
    >
      <p role="status">{message}</p>
      {changed && (
        <button
          type="button"
          onClick={onUndo}
          className="cursor-pointer rounded-[7px] bg-[#e3e6ec] px-3 py-1 font-medium text-[#3d4452] hover:bg-[#d8dce4]"
        >
          Undo
        </button>
      )}
    </div>
  )
}
