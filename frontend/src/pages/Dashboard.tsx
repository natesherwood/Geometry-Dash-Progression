import { useCallback, useEffect, useState } from 'react'
import { api } from '@/lib/api'
import type { ActiveRec, Profile } from '@/lib/types'
import { SkillRadar } from '@/components/SkillRadar'
import { RecCard } from '@/components/RecCard'

export function Dashboard() {
  const [profile, setProfile] = useState<Profile | null>(null)
  const [recs,    setRecs]    = useState<ActiveRec[] | null>(null)
  const [err,     setErr]     = useState<string | null>(null)
  const [refreshing, setRefreshing] = useState(false)

  const loadAll = useCallback(async () => {
    setErr(null)
    try {
      const [p, r] = await Promise.all([api.profile(), api.currentRecs()])
      setProfile(p); setRecs(r)
      // First-visit nicety: if the user has completions but no active set yet,
      // trigger one refresh automatically so they see picks without a click.
      if (r.length === 0 && p.completionCount > 0) {
        setRefreshing(true)
        try { setRecs(await api.refreshRecs(false)) } finally { setRefreshing(false) }
      }
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'load failed')
    }
  }, [])

  useEffect(() => { loadAll() }, [loadAll])

  async function refresh(force = false) {
    setRefreshing(true)
    try {
      const r = await api.refreshRecs(force)
      setRecs(r)
    } catch (e) {
      setErr(e instanceof Error ? e.message : 'refresh failed')
    } finally {
      setRefreshing(false)
    }
  }

  async function completeRec(rec: ActiveRec) {
    try { await api.complete(rec.gdLevelId) } catch { /* may already be completed */ }
    await loadAll()
  }

  async function attemptRec(rec: ActiveRec, percent: number) {
    await api.attempt(rec.gdLevelId, percent)
  }

  async function dismissRec(rec: ActiveRec) {
    await api.dismissRec(rec.id)
    setRecs(prev => prev?.filter(r => r.id !== rec.id) ?? null)
  }

  if (err) return <div className="text-bad text-sm">{err}</div>
  if (!profile) return <div className="text-mute text-sm">loading…</div>

  const tierBar = profile.tier.requiredHere && profile.tier.requiredHere > 0
    ? Math.min(100, Math.round(100 * profile.tier.completedHere / profile.tier.requiredHere))
    : 0

  return (
    <div className="space-y-6">
      {/* top row: tier + radar */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-4">
        <div className="bg-panel border border-line rounded p-4 lg:col-span-1 flex flex-col gap-3">
          <div className="text-xs uppercase text-mute">tier</div>
          <div className="text-2xl font-medium">{profile.tier.current ?? '—'}</div>
          <div className="text-xs text-mute">
            {profile.tier.completedHere}/{profile.tier.requiredHere ?? '?'} completed in this tier
          </div>
          <div className="h-2 w-full bg-bg border border-line rounded overflow-hidden">
            <div className="h-full bg-accent" style={{ width: `${tierBar}%` }} />
          </div>
          {profile.tier.next && (
            <div className="text-xs text-mute">
              next: <span className="text-ink">{profile.tier.next}</span>
              {' '}({profile.tier.completedNext}/{profile.tier.requiredNext})
            </div>
          )}
          <div className="text-xs text-mute mt-2">
            {profile.completionCount} total completions
          </div>
        </div>

        <div className="bg-panel border border-line rounded p-4 lg:col-span-2">
          <div className="text-xs uppercase text-mute mb-2">skill profile</div>
          <SkillRadar
            skills={profile.skills}
            strong={profile.strongSkills}
            weak={profile.weakSkills}
          />
          <div className="flex gap-4 text-[11px] mt-2 text-mute">
            <span><span className="text-good">★</span> strong: {profile.strongSkills.join(', ') || '—'}</span>
            <span>· weak: {profile.weakSkills.join(', ') || '—'}</span>
          </div>
        </div>
      </div>

      {/* recommendations */}
      <div>
        <div className="flex items-center justify-between mb-3">
          <div className="text-xs uppercase text-mute">recommendations</div>
          <div className="flex gap-2">
            <button
              onClick={() => refresh(false)}
              disabled={refreshing}
              className="text-xs px-2 py-1 border border-line text-mute rounded hover:text-ink disabled:opacity-50"
            >{refreshing ? 'refreshing…' : 'load'}</button>
            <button
              onClick={() => refresh(true)}
              disabled={refreshing}
              className="text-xs px-2 py-1 border border-line text-mute rounded hover:text-ink disabled:opacity-50"
            >force refresh</button>
          </div>
        </div>
        {recs === null ? (
          <div className="text-mute text-sm">loading…</div>
        ) : recs.length === 0 ? (
          <div className="bg-panel border border-line rounded p-6 text-center text-mute text-sm">
            no active recommendations — click <span className="text-ink">load</span> to ask the coach.
          </div>
        ) : (
          <div className="grid grid-cols-1 md:grid-cols-3 gap-3">
            {(['comfort', 'stretch', 'reach'] as const).map(slot => {
              const r = recs.find(x => x.slot === slot)
              if (!r) return (
                <div key={slot} className="bg-panel border border-line border-dashed rounded p-4 text-mute text-xs">
                  <div className="uppercase tracking-wide mb-2">{slot}</div>
                  (no pick — refresh)
                </div>
              )
              return (
                <RecCard
                  key={r.id} rec={r}
                  onComplete={() => completeRec(r)}
                  onAttempt={(p) => attemptRec(r, p)}
                  onDismiss={() => dismissRec(r)}
                />
              )
            })}
          </div>
        )}
      </div>
    </div>
  )
}
