// Mirrors the .NET DTOs in Struct.BLL.Core.Recommendation.Models (camelCased by ASP.NET JSON).

export type Purpose = 'Gaming' | 'Work' | 'Office'

// GET /api/config — engine policy the UI must not duplicate.
export interface AppConfig {
  minBudget: number
  purposes: Purpose[]
  bottleneckThreshold: number
  bottleneckPurposes: Purpose[]
}

export interface RecommendationRequest {
  budget: number
  purpose: Purpose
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
  component: ComponentDto
}

export interface SlotRecommendation {
  category: string
  allocatedBudget: number
  priceShare: number // 0..1 of the build's actual price
  // Facts for the "why this part" labels; absent on an older API.
  overallRank?: number
  overallCount?: number
  bestCompatiblePrice?: number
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
  power?: { psuWatts: number; requiredWatts: number } | null
}
