import { useEffect, useState } from 'react'
import { api } from '@/lib/api'
import type { LevelSummary } from '@/lib/types'
import { LevelDetailModal } from '@/components/LevelDetailModal'

export function Aredl() {
  const [page, setPage] = useState(1)
  const [q,    setQ]    = useState('')
  const [data, setData] = useState<{ total: number; items: LevelSummary[] } | null>(null)
  const [completed, setCompleted] = useState<Map<number, number>>(new Map())
  const [attempts,  setAttempts]  = useState<Map<number, number>>(new Map())
  const [err,  setErr]  = useState<string | null>(null)
  const [openId, setOpenId] = useState<number | null>(null)
  const perPage = 25

  useEffect(() => {
    api.listCompletions().then(rows =>
      setCompleted(new Map(rows.map(r => [r.gdLevelId, r.id])))
    ).catch(() => {})
    api.listAttempts().then(rows =>
      setAttempts(new Map(rows.map(r => [r.gdLevelId, r.bestPercent])))
    ).catch(() => {})
  }, [])

  useEffect(() => {
    api.levels({ source: 'aredl', q: q || undefined, page, perPage })
      .then(r => setData({ total: r.total, items: r.items }))
      .catch(e => setErr(e instanceof Error ? e.message : 'load failed'))
  }, [q, page])

  const totalPages = data ? Math.max(1, Math.ceil(data.total / perPage)) : 1

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center gap-3">
        <div className="text-sm">
          <span className="text-xs uppercase text-mute mr-2">AREDL</span>
          extreme demon list (rank 1 = hardest)
        </div>
        <div className="ml-auto flex items-center gap-2">
          <input
            value={q}
            onChange={e => { setPage(1); setQ(e.target.value) }}
            placeholder="search name…"
            className="bg-bg border border-line rounded px-2 py-1 text-ink text-sm w-48"
          />
        </div>
      </div>

      {err && <div className="text-bad text-sm">{err}</div>}

      <div className="bg-panel border border-line rounded">
        <table className="w-full text-sm">
          <thead className="text-xs text-mute uppercase">
            <tr className="border-b border-line">
              <th className="text-right py-2 px-3 w-14">rank</th>
              <th className="py-2 px-2 w-20"></th>
              <th className="text-left  py-2 px-2">name</th>
              <th className="text-left  py-2 px-2 hidden md:table-cell">tags</th>
              <th className="text-right py-2 px-3 hidden sm:table-cell">status</th>
              <th className="py-2 px-2 w-8"></th>
            </tr>
          </thead>
          <tbody>
            {(data?.items ?? [])
              .sort((a, b) => (a.aredlPosition ?? 9999) - (b.aredlPosition ?? 9999))
              .map(l => {
                const done = completed.has(l.gdLevelId)
                const att  = attempts.get(l.gdLevelId)
                return (
                  <tr
                    key={l.gdLevelId}
                    className="border-b border-line/60 hover:bg-panel2/40 cursor-pointer"
                    onClick={() => setOpenId(l.gdLevelId)}
                  >
                    <td className="py-2 px-3 text-right font-mono text-accent">
                      #{l.aredlPosition ?? '—'}
                    </td>
                    <td className="py-1 px-2">
                      {l.thumbnailUrl ? (
                        <img
                          src={l.thumbnailUrl} alt=""
                          loading="lazy"
                          className="h-9 w-16 object-cover rounded border border-line"
                        />
                      ) : (
                        <div className="h-9 w-16 rounded border border-dashed border-line/50" />
                      )}
                    </td>
                    <td className="py-2 px-2">
                      <span className={done ? 'text-mute line-through' : 'text-ink'}>{l.name}</span>
                    </td>
                    <td className="py-2 px-2 hidden md:table-cell">
                      <div className="flex flex-wrap gap-1">
                        {l.tags.slice(0, 3).map(t =>
                          <span key={t} className="text-[10px] px-1.5 py-0.5 bg-bg border border-line rounded">{t}</span>
                        )}
                      </div>
                    </td>
                    <td className="py-2 px-3 text-right text-xs hidden sm:table-cell">
                      {done ? <span className="text-good">beaten</span>
                            : att !== undefined ? <span className="text-warn">{att}%</span>
                            : <span className="text-mute">—</span>}
                    </td>
                    <td className="py-2 px-2 text-right text-mute text-xs">›</td>
                  </tr>
                )
              })}
            {data && data.items.length === 0 && (
              <tr><td colSpan={6} className="text-center py-6 text-mute text-sm">no AREDL levels on this page</td></tr>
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
