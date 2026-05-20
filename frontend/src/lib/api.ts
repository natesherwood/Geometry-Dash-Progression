// Tiny wrapper around fetch. Vite proxies /api/* to the C# API on :5189.

const BASE = '/api'

function getToken(): string | null {
  return localStorage.getItem('gd_token')
}

export function setToken(t: string | null) {
  if (t) localStorage.setItem('gd_token', t)
  else   localStorage.removeItem('gd_token')
}

class ApiError extends Error {
  status: number
  body: unknown
  constructor(status: number, body: unknown, message: string) {
    super(message)
    this.status = status
    this.body   = body
  }
}

async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers)
  headers.set('Content-Type', 'application/json')
  const tok = getToken()
  if (tok) headers.set('Authorization', `Bearer ${tok}`)

  const r = await fetch(`${BASE}${path}`, { ...init, headers })

  if (r.status === 204) return undefined as T
  const text = await r.text()
  const body = text ? JSON.parse(text) : null
  if (!r.ok) {
    throw new ApiError(r.status, body, `HTTP ${r.status} ${path}: ${text.slice(0, 200)}`)
  }
  return body as T
}

export const api = {
  // auth
  register: (email: string, password: string) =>
    request<import('./types').AuthResponse>(
      '/auth/register', { method: 'POST', body: JSON.stringify({ email, password }) }),
  login: (email: string, password: string) =>
    request<import('./types').AuthResponse>(
      '/auth/login', { method: 'POST', body: JSON.stringify({ email, password }) }),

  // me
  profile: () =>
    request<import('./types').Profile>('/users/me/profile'),
  snapshotHistory: () =>
    request<import('./types').SnapshotPoint[]>('/users/me/snapshot-history'),
  tierBreakdown: () =>
    request<import('./types').TierBreakdownRow[]>('/users/me/tier-breakdown'),

  // levels
  levels: (q: { tier?: string; skill?: string; source?: 'gddp' | 'aredl'; q?: string; page?: number; perPage?: number }) => {
    const p = new URLSearchParams()
    if (q.tier)    p.set('tier', q.tier)
    if (q.skill)   p.set('skill', q.skill)
    if (q.source)  p.set('source', q.source)
    if (q.q)       p.set('q', q.q)
    if (q.page)    p.set('page', String(q.page))
    if (q.perPage) p.set('perPage', String(q.perPage))
    return request<import('./types').LevelsPage>(`/levels?${p.toString()}`)
  },
  level: (id: number) =>
    request<import('./types').LevelDetail>(`/levels/${id}`),

  // completions
  complete:   (gdLevelId: number) =>
    request<{ id: number }>('/completions',
      { method: 'POST', body: JSON.stringify({ gdLevelId }) }),
  uncomplete: (completionId: number) =>
    request<void>(`/completions/${completionId}`, { method: 'DELETE' }),
  listCompletions: () =>
    request<{ id: number; gdLevelId: number; completedAt: string; source: string }[]>('/completions'),

  // attempts
  attempt: (gdLevelId: number, bestPercent: number) =>
    request<void>('/attempts',
      { method: 'POST', body: JSON.stringify({ gdLevelId, bestPercent }) }),
  listAttempts: () =>
    request<{ gdLevelId: number; bestPercent: number; attemptCount: number; lastTriedAt: string }[]>('/attempts'),

  // recommendations
  currentRecs: () =>
    request<import('./types').ActiveRec[]>('/recommendations/current'),
  refreshRecs: (force = false) =>
    request<import('./types').ActiveRec[]>(
      `/recommendations/refresh${force ? '?force=true' : ''}`, { method: 'POST' }),
  dismissRec: (id: number) =>
    request<void>(`/recommendations/${id}/dismiss`, { method: 'POST' }),
}

export { ApiError }
