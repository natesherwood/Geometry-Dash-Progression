import { useEffect, useMemo, useState } from 'react'
import {
  CartesianGrid, Legend, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis,
} from 'recharts'
import { api } from '@/lib/api'
import type { Profile as ProfileData, SnapshotPoint, TierBreakdownRow } from '@/lib/types'

// Color palette per skill — stable so the user maps a line to a skill quickly.
const SKILL_COLORS: Record<string, string> = {
  chokepoints: '#ef4444',
  duals:       '#f59e0b',
  fastPaced:   '#eab308',
  cps:         '#84cc16',
  memory:      '#22c55e',
  nerve:       '#14b8a6',
  ship:        '#3b82f6',
  swing:       '#8b5cf6',
  timings:     '#ec4899',
  wave:        '#06b6d4',
}

export function Profile() {
  const [prof, setProf] = useState<ProfileData | null>(null)
  const [snaps, setSnaps] = useState<SnapshotPoint[] | null>(null)
  const [tiers, setTiers] = useState<TierBreakdownRow[] | null>(null)
  const [err, setErr] = useState<string | null>(null)

  useEffect(() => {
    Promise.all([api.profile(), api.snapshotHistory(), api.tierBreakdown()])
      .then(([p, s, t]) => { setProf(p); setSnaps(s); setTiers(t) })
      .catch(e => setErr(e instanceof Error ? e.message : 'load failed'))
  }, [])

  const chartData = useMemo(() => (snaps ?? []).map(p => ({
    n: p.completionCount,
    ...p.skills,
  })), [snaps])

  if (err) return <div className="text-bad text-sm">{err}</div>
  if (!prof || !snaps || !tiers) return <div className="text-mute text-sm">loading…</div>

  const totalXp = Object.values(prof.rawSkills).reduce((a, b) => a + b, 0)

  return (
    <div className="space-y-6">
      {/* stat cards */}
      <div className="grid grid-cols-2 md:grid-cols-4 gap-3">
        <Stat label="completions" value={prof.completionCount.toString()} />
        <Stat label="current tier" value={prof.tier.current ?? '—'} />
        <Stat
          label="this tier"
          value={`${prof.tier.completedHere}/${prof.tier.requiredHere ?? '?'}`}
        />
        <Stat label="total skill points" value={totalXp.toString()} />
      </div>

      {/* tier breakdown */}
      <section>
        <div className="text-xs uppercase text-mute mb-2">tier breakdown</div>
        <div className="bg-panel border border-line rounded divide-y divide-line">
          {tiers.map(t => {
            const cap = t.reqLevels ?? 1
            const pct = Math.min(100, Math.round(100 * t.completed / cap))
            const isCurrent = t.name === prof.tier.current
            return (
              <div key={t.saveId} className="flex items-center gap-3 px-3 py-2">
                <div className={`w-24 text-sm ${isCurrent ? 'text-ink font-medium' : 'text-mute'}`}>
                  {t.name}
                </div>
                <div className="flex-1 h-2 bg-bg border border-line rounded overflow-hidden">
                  <div
                    className={isCurrent ? 'h-full bg-accent' : 'h-full bg-mute/60'}
                    style={{ width: `${pct}%` }}
                  />
                </div>
                <div className="w-16 text-right font-mono text-xs text-mute">
                  {t.completed}/{t.reqLevels ?? '?'}
                </div>
              </div>
            )
          })}
        </div>
      </section>

      {/* skill progression */}
      <section>
        <div className="text-xs uppercase text-mute mb-2">skill progression</div>
        {chartData.length < 2 ? (
          <div className="bg-panel border border-line rounded p-6 text-center text-mute text-sm">
            complete at least 2 levels to see your progression chart
          </div>
        ) : (
          <div className="bg-panel border border-line rounded p-3 h-80">
            <ResponsiveContainer>
              <LineChart data={chartData} margin={{ left: -10, right: 20, top: 8, bottom: 6 }}>
                <CartesianGrid stroke="rgb(40 46 58)" strokeDasharray="3 3" />
                <XAxis
                  dataKey="n"
                  tick={{ fill: 'rgb(140 150 165)', fontSize: 11 }}
                  label={{ value: 'completions', position: 'insideBottom', offset: -2,
                           fill: 'rgb(140 150 165)', fontSize: 11 }}
                />
                <YAxis tick={{ fill: 'rgb(140 150 165)', fontSize: 11 }} />
                <Tooltip
                  contentStyle={{
                    background: 'rgb(20 24 32)', border: '1px solid rgb(40 46 58)',
                    fontSize: 12, color: 'rgb(225 230 240)',
                  }}
                />
                <Legend
                  wrapperStyle={{ fontSize: 11 }}
                  iconSize={8}
                />
                {Object.keys(SKILL_COLORS).map(skill => (
                  <Line
                    key={skill}
                    type="monotone"
                    dataKey={skill}
                    stroke={SKILL_COLORS[skill]}
                    strokeWidth={1.5}
                    dot={false}
                    activeDot={{ r: 3 }}
                  />
                ))}
              </LineChart>
            </ResponsiveContainer>
          </div>
        )}
      </section>
    </div>
  )
}


function Stat({ label, value }: { label: string; value: string }) {
  return (
    <div className="bg-panel border border-line rounded p-3">
      <div className="text-[10px] uppercase text-mute">{label}</div>
      <div className="text-xl font-medium mt-1">{value}</div>
    </div>
  )
}
