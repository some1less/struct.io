import * as SliderPrimitive from '@radix-ui/react-slider'

interface SliderProps {
  value: number
  min: number
  max: number
  step?: number
  label: string
  onValueChange: (v: number) => void
}

export function Slider({ value, min, max, step = 100, label, onValueChange }: SliderProps) {
  return (
    <SliderPrimitive.Root
      className="relative flex h-5 w-full touch-none items-center select-none"
      value={[value]}
      min={min}
      max={max}
      step={step}
      onValueChange={(v) => onValueChange(v[0])}
    >
      <SliderPrimitive.Track className="relative h-1.5 w-full grow rounded-full bg-surface-2">
        <SliderPrimitive.Range className="absolute h-full rounded-full bg-(--px-accent)" />
      </SliderPrimitive.Track>
      <SliderPrimitive.Thumb
        aria-label={label}
        className="block size-5 cursor-grab rounded-full border-2 border-(--px-accent) bg-surface shadow-md active:cursor-grabbing"
      />
    </SliderPrimitive.Root>
  )
}
