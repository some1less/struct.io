// Mirrors the .NET DTOs in Struct.BLL.Core.Recommendation.Models (camelCased by ASP.NET JSON).

export type Purpose = 'Gaming' | 'Work' | 'Office'

// GET /api/config — engine policy the UI must not duplicate.
export interface AppConfig {
  minBudget: number
  purposes: Purpose[]
  bottleneckThreshold: number
  bottleneckPurposes: Purpose[]
  /** In order of popularity. */
  games: GameOption[]
}

export interface GameOption {
  id: string
  name: string
  minBudget: number
}

export interface RecommendationRequest {
  budget: number
  purpose: Purpose
  pinnedComponentIds: number[]
  games: string[]
}

export interface ComponentDto {
  id: number
  name: string
  category: string
  brand: string
  price: number
  sourceUrl?: string | null
  technicalSpecs: Record<string, string>
}

export interface RankedComponent {
  rank: number
  performanceScore: number // 0..1, sqrt-curved by the scorer
  scoreSource: 'Benchmark' | 'Heuristic' | 'None' // PassMark ratio, spec heuristic, or no score (PSU, CPU/GPU unknown to PassMark)
  component: ComponentDto
}

export interface SlotRecommendation {
  category: string
  allocatedBudget: number
  isPinned: boolean
  overallRank: number
  overallCount: number
  recommendations: RankedComponent[]
}

export interface FailedSlot {
  category: string
  reason: string
}

export interface RecommendationResult {
  purpose: string
  totalBudget: number
  actualTotalPrice: number
  isSuccess: boolean
  message: string
  slots: SlotRecommendation[]
  failedSlots: FailedSlot[]
  games: string[]
  unmetGames: string[]
  power: { psuWatts: number; requiredWatts: number } | null
}
