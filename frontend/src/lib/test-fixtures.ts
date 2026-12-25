// Invented parts and prices only.
import type { RecommendationResult, SlotRecommendation, RankedComponent } from './types'

export function slot(
  category: string,
  specs: Record<string, string> = {},
  extra: Partial<SlotRecommendation> & { score?: number; source?: RankedComponent['scoreSource'] } = {},
): SlotRecommendation {
  const { score = 0.8, source = 'Benchmark', ...rest } = extra
  const component = { id: 1, name: `Test ${category}`, category, brand: 'Acme', price: 100, technicalSpecs: specs }
  return {
    category,
    allocatedBudget: 0,
    isPinned: false,
    overallRank: 1,
    overallCount: 1,
    recommendations: [{ rank: 1, performanceScore: score, scoreSource: source, component }],
    ...rest,
  }
}

export function result(slots: SlotRecommendation[], extra: Partial<RecommendationResult> = {}): RecommendationResult {
  return {
    purpose: 'Gaming',
    totalBudget: 5000,
    actualTotalPrice: 4000,
    isSuccess: true,
    message: '',
    slots,
    failedSlots: [],
    games: [],
    unmetGames: [],
    tasks: [],
    unmetTasks: [],
    power: null,
    ...extra,
  }
}

export const ALL_CATEGORIES = ['Cpu', 'Gpu', 'Motherboard', 'Ram', 'Ssd', 'Psu', 'Case', 'Cooler']
