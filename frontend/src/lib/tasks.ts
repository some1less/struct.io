import type { TaskOption } from './types'

// The line under a task's name. Every number is a minimum, and the line must say so.
export function taskNeeds({ needsGpu, minCpuCores, minRamGb, minGpuVramGb }: TaskOption): string {
  const least = [
    minCpuCores && `${minCpuCores} cores`,
    minRamGb && `${minRamGb} GB`,
    minGpuVramGb && `${minGpuVramGb} GB VRAM`,
  ]
    .filter(Boolean)
    .join(', ')
  if (needsGpu) return least && `At least ${least}`
  return least ? `At least ${least}. No card needed` : 'No graphics card needed'
}
