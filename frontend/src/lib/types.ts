// Mirrors the response shapes returned by the C# API.

export type Source = 'gddp' | 'aredl' | 'both'

export interface LevelSummary {
  gdLevelId: number
  name: string
  difficulty: number | null
  aredlPosition: number | null
  source: Source
  tier: string | null
  thumbnailUrl: string | null
  tags: string[]
}

export interface LevelsPage {
  page: number
  perPage: number
  total: number
  items: LevelSummary[]
}

export interface Verification {
  videoUrl: string
  submitter: string | null
  achievedAt: string
}

export interface LevelDetail {
  gdLevelId: number
  name: string
  difficulty: number | null
  aredlPosition: number | null
  aredlPoints: number | null
  source: Source
  tier: string | null
  thumbnailUrl: string | null
  skills: Record<string, number>
  tags: string[]
  verifications: Verification[]
}

export interface TierStanding {
  current: string | null
  currentSaveId: string | null
  next: string | null
  nextSaveId: string | null
  completedHere: number
  requiredHere: number | null
  completedNext: number
  requiredNext: number | null
}

export interface Profile {
  completionCount: number
  skills: Record<string, number>      // normalized 0..100
  rawSkills: Record<string, number>
  strongSkills: string[]
  weakSkills: string[]
  tier: TierStanding
}

export type RecSlot = 'comfort' | 'stretch' | 'reach'
export type RecConfidence = 'plausible' | 'stretch' | 'aspirational'

export interface ActiveRec {
  id: number
  slot: RecSlot
  confidence: RecConfidence
  gdLevelId: number
  levelName: string
  aredlPosition: number | null
  thumbnailUrl: string | null
  reasoning: string
  generatedAt: string
  fromCache: boolean
}

export interface AuthResponse {
  userId: number
  email: string
  token: string
}

export interface SnapshotPoint {
  at: string                          // ISO datetime
  completionCount: number
  skills: Record<string, number>      // cumulative raw sums (0..N*3)
}

export interface TierBreakdownRow {
  saveId: string
  name: string
  ord: number
  reqLevels: number | null
  completed: number
}
