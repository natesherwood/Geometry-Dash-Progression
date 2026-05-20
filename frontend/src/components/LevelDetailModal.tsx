import { useEffect, useState } from 'react'
import { api } from '@/lib/api'
import type { LevelDetail } from '@/lib/types'
import { Modal } from './Modal'

interface Props {
  // Pass either a fully-loaded LevelDetail or a gdLevelId to lazy-load it.
  gdLevelId: number | null
  initialBestPercent?: number
  onClose: () => void
  onCompleted?: (gdLevelId: number, completionId: number) => void
  onAttempted?: (gdLevelId: number, percent: number) => void
}


export function LevelDetailModal({
  gdLevelId, initialBestPercent = 0, onClose, onCompleted, onAttempted,
}: Props) {
  const [detail, setDetail] = useState<LevelDetail | null>(null)
  const [pct, setPct] = useState(initialBestPercent)
  const [err, setErr] = useState<string | null>(null)

  useEffect(() => {
    if (gdLevelId == null) { setDetail(null); return }
    setDetail(null); setErr(null); setPct(initialBestPercent)
    api.level(gdLevelId)
      .then(setDetail)
      .catch(e => setErr(e instanceof Error ? e.message : 'failed to load level'))
  }, [gdLevelId, initialBestPercent])

  async function markComplete() {
    if (!detail) return
    const r = await api.complete(detail.gdLevelId).catch(() => null)
    if (r && onCompleted) onCompleted(detail.gdLevelId, r.id)
    onClose()
  }

  async function saveAttempt() {
    if (!detail) return
    await api.attempt(detail.gdLevelId, pct)
    if (onAttempted) onAttempted(detail.gdLevelId, pct)
    onClose()
  }

  return (
    <Modal open={gdLevelId != null} onClose={onClose} title={detail?.name ?? 'loading…'}>
      {err && <div className="text-bad text-sm">{err}</div>}
      {!detail && !err && <div className="text-mute text-sm">loading…</div>}
      {detail && (
        <div className="space-y-4">
          {detail.thumbnailUrl && (
            <img
              src={detail.thumbnailUrl} alt=""
              className="w-full aspect-video object-cover rounded border border-line bg-bg"
            />
          )}
          <div className="grid grid-cols-2 gap-2 text-xs">
            <Field label="GD level id"   value={detail.gdLevelId.toString()} mono />
            <Field label="GDDP tier"     value={detail.tier ?? '—'} />
            <Field label="AREDL rank"    value={detail.aredlPosition !== null ? `#${detail.aredlPosition}` : '—'} />
            <Field label="AREDL points"  value={detail.aredlPoints?.toString() ?? '—'} />
          </div>
          <div>
            <div className="text-xs uppercase text-mute mb-1">skill ratings</div>
            <div className="grid grid-cols-2 gap-x-3 gap-y-1 text-xs">
              {Object.entries(detail.skills).map(([s, v]) => (
                <div key={s} className="flex items-center justify-between">
                  <span className="text-mute">{s}</span>
                  <span className={`font-mono ${v >= 2 ? 'text-ink' : 'text-mute'}`}>{v}/3</span>
                </div>
              ))}
            </div>
          </div>
          {detail.tags.length > 0 && (
            <div>
              <div className="text-xs uppercase text-mute mb-1">tags</div>
              <div className="flex flex-wrap gap-1">
                {detail.tags.map(t =>
                  <span key={t} className="text-[10px] px-1.5 py-0.5 bg-bg border border-line rounded">{t}</span>
                )}
              </div>
            </div>
          )}

          <div className="border-t border-line pt-3 space-y-3">
            <div>
              <div className="text-xs text-mute mb-1">
                best percent so far: <span className="text-ink font-mono">{pct}%</span>
              </div>
              <input
                type="range" min={0} max={100} value={pct}
                onChange={e => setPct(Number(e.target.value))}
                className="w-full accent-accent"
              />
            </div>
            <div className="flex gap-2">
              <button
                onClick={saveAttempt}
                className="flex-1 text-xs py-2 border border-line text-ink rounded hover:bg-panel2"
              >save attempt ({pct}%)</button>
              <button
                onClick={markComplete}
                className="flex-1 text-xs py-2 bg-accent text-bg rounded font-medium hover:opacity-90"
              >mark beaten</button>
            </div>
          </div>

          {detail.verifications.length > 0 ? (
            <div className="border-t border-line pt-3">
              <div className="text-xs uppercase text-mute mb-2">verifications</div>
              <ul className="space-y-1">
                {detail.verifications.map(v => (
                  <li key={v.videoUrl} className="text-xs flex items-center justify-between gap-2">
                    <span className="text-ink truncate">{v.submitter ?? 'unknown'}</span>
                    <a
                      href={v.videoUrl} target="_blank" rel="noreferrer"
                      className="text-accent hover:opacity-80 font-mono shrink-0"
                    >watch ›</a>
                  </li>
                ))}
              </ul>
            </div>
          ) : (
            <a
              href={`https://www.youtube.com/results?search_query=${encodeURIComponent(`geometry dash ${detail.name} verification`)}`}
              target="_blank" rel="noreferrer"
              className="block text-center text-xs text-mute hover:text-ink border-t border-line pt-3"
            >search youtube ›</a>
          )}
        </div>
      )}
    </Modal>
  )
}


function Field({ label, value, mono = false }: { label: string; value: string; mono?: boolean }) {
  return (
    <div>
      <div className="text-mute uppercase tracking-wide">{label}</div>
      <div className={`${mono ? 'font-mono' : ''} text-ink`}>{value}</div>
    </div>
  )
}
