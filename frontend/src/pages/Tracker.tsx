import { useEffect, useState } from 'react'
import { api } from '@/lib/api'
import type { LevelSummary } from '@/lib/types'
import { LevelDetailModal } from '@/components/LevelDetailModal'

const TIERS = ['beginner','bronze','silver','gold','amber','platinum','sapphire','jade',
               'emerald','ruby','diamond','pearl','onyx','amethyst','azurite','obsidian'] as const

export function Tracker() {
  const [tier,    setTier]    = useState<string>('beginner')
  const [q,       setQ]       = useState<string>('')
  const [page,    setPage]    = useState<number>(1)
  const [data,    setData]    = useState<{ total: number; items: LevelSummary[] } | null>(null)
  const [completed, setCompleted] = useState<Map<number, number>>(new Map())  // levelId -> completionId
  const [attempts,  setAttempts]  = useState<Map<number, number>>(new Map())   // levelId -> bestPercent
  const [err,     setErr]     = useState<string | null>(null)
  const [openId,  setOpenId]  = useState<number | null>(null)
  const perPage = 25

  useEffect(() => {
    api.listCompletions().then(rows =>
      setCompleted(new Map(rows.map(r => [r.gdLevelId, r.id])))
    ).catch(e => setErr(e instanceof Error ? e.message : 'load failed'))
    api.listAttempts().then(rows =>
      setAttempts(new Map(rows.map(r => [r.gdLevelId, r.bestPercent])))
    ).catch(() => {})
  }, [])

  useEffect(() => {
    api.levels({ tier, q: q || undefined, page, perPage })
      .then(r => setData({ total: r.total, items: r.items }))
      .catch(e => setErr(e instanceof Error ? e.message : 'load failed'))
  }, [tier, q, page])

  async function toggle(l: LevelSummary) {
    const existing = completed.get(l.gdLevelId)
    if (existing) {
      await api.uncomplete(existing)
      setCompleted(prev => { const m = new Map(prev); m.delete(l.gdLevelId); return m })
    } else {
      const r = await api.complete(l.gdLevelId).catch(() => null)
      if (r) setCompleted(prev => { const m = new Map(prev); m.set(l.gdLevelId, r.id); return m })
    }
  }

  const totalPages = data ? Math.max(1, Math.ceil(data.total / perPage)) : 1

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center gap-3">
        <label className="text-xs text-mute flex items-center gap-2">
          tier
          <select
            value={tier}
            onChange={e => { setPage(1); setTier(e.target.value) }}
            className="bg-bg border border-line rounded px-2 py-1 text-ink"
          >
            {TIERS.map(t => <option key={t} value={t}>{t}</option>)}
          </select>
        </label>
        <label className="text-xs text-mute flex items-center gap-2">
          search
          <input
            value={q}
            onChange={e => { setPage(1); setQ(e.target.value) }}
            placeholder="level name…"
            className="bg-bg border border-line rounded px-2 py-1 text-ink w-48"
          />
        </label>
        <div className="ml-auto text-xs text-mute">
          {data ? `${data.total} levels in ${tier}${q ? ` matching "${q}"` : ''}` : ''}
          <span className="ml-3 text-mute/70">click any row for details + video</span>
        </div>
      </div>

      {err && <div className="text-bad text-sm">{err}</div>}

      <div className="bg-panel border border-line rounded">
        <table className="w-full text-sm">
          <thead className="text-xs text-mute uppercase">
            <tr className="border-b border-line">
              <th className="w-10 py-2"></th>
              <th className="w-16 py-2"></th>
              <th className="text-left py-2 px-2">name</th>
              <th className="text-right py-2 px-2 hidden md:table-cell w-20">progress</th>
              <th className="text-right py-2 px-2 hidden sm:table-cell w-20">AREDL</th>
              <th className="text-left py-2 px-2 hidden lg:table-cell">tags</th>
              <th className="py-2 px-2 w-8"></th>
            </tr>
          </thead>
          <tbody>
            {(data?.items ?? []).map(l => {
              const done = completed.has(l.gdLevelId)
              const att  = attempts.get(l.gdLevelId)
              return (
                <tr
                  key={l.gdLevelId}
                  className="border-b border-line/60 hover:bg-panel2/40"
                >
                  <td className="py-2 px-2 text-center">
                    <input
                      type="checkbox"
                      checked={done}
                      onChange={() => toggle(l)}
                      onClick={e => e.stopPropagation()}
                      className="accent-accent"
                    />
                  </td>
                  <td className="py-1 px-2 cursor-pointer" onClick={() => setOpenId(l.gdLevelId)}>
                    {l.thumbnailUrl ? (
                      <img
                        src={l.thumbnailUrl} alt=""
                        loading="lazy"
                        className="h-8 w-14 object-cover rounded border border-line"
                      />
                    ) : (
                      <div className="h-8 w-14 rounded border border-dashed border-line/50" />
                    )}
                  </td>
                  <td className="py-2 px-2 cursor-pointer" onClick={() => setOpenId(l.gdLevelId)}>
                    <span className={done ? 'text-mute line-through' : 'text-ink'}>{l.name}</span>
                  </td>
                  <td className="py-2 px-2 text-right text-xs hidden md:table-cell">
                    {done ? <span className="text-good">beaten</span>
                          : att !== undefined ? <span className="text-warn">{att}%</span>
                          : <span className="text-mute">—</span>}
                  </td>
                  <td className="py-2 px-2 text-right hidden sm:table-cell">
                    {l.aredlPosition !== null
                      ? <span className="font-mono text-xs text-accent">#{l.aredlPosition}</span>
                      : <span className="text-mute text-xs">—</span>}
                  </td>
                  <td className="py-2 px-2 hidden lg:table-cell">
                    <div className="flex flex-wrap gap-1">
                      {l.tags.slice(0, 4).map(t =>
                        <span key={t} className="text-[10px] px-1.5 py-0.5 bg-bg border border-line rounded">{t}</span>
                      )}
                    </div>
                  </td>
                  <td className="py-2 px-2 text-right text-mute text-xs cursor-pointer"
                      onClick={() => setOpenId(l.gdLevelId)}>›</td>
                </tr>
              )
            })}
            {data && data.items.length === 0 && (
              <tr><td colSpan={7} className="text-center py-6 text-mute text-sm">no matches</td></tr>
            )}
          </tbody>
        </table>
      </div>

      <div className="flex items-center justify-between text-xs text-mute">
        <button
          onClick={() => setPage(p => Math.max(1, p - 1))}
          disabled={page <= 1}
          className="px-2 py-1 border border-line rounded disabled:opacity-40"
        >prev</button>
        <span>page {page} / {totalPages}</span>
        <button
          onClick={() => setPage(p => Math.min(totalPages, p + 1))}
          disabled={page >= totalPages}
          className="px-2 py-1 border border-line rounded disabled:opacity-40"
        >next</button>
      </div>

      <LevelDetailModal
        gdLevelId={openId}
        initialBestPercent={openId !== null ? attempts.get(openId) ?? 0 : 0}
        onClose={() => setOpenId(null)}
        onCompleted={(id, completionId) =>
          setCompleted(prev => new Map(prev).set(id, completionId))}
        onAttempted={(id, percent) =>
          setAttempts(prev => new Map(prev).set(id, percent))}
      />
    </div>
  )
}
