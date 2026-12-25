import { describe, expect, it } from 'vitest'
import { taskNeeds } from './tasks'

const task = (needsGpu: boolean, minCpuCores = 0, minRamGb = 0, minGpuVramGb = 0) =>
  ({ id: 't', name: 'Task', minBudget: 3000, needsGpu, minCpuCores, minRamGb, minGpuVramGb })

describe('taskNeeds', () => {
  it.each([
    [task(false), 'No graphics card needed'],
    [task(false, 4, 16), 'At least 4 cores, 16 GB. No card needed'],
    [task(true, 8, 32, 8), 'At least 8 cores, 32 GB, 8 GB VRAM'],
    [task(true), ''],
  ])('says the least a task asks for: %o', (option, line) => {
    expect(taskNeeds(option)).toBe(line)
  })
})
