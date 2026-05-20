import { useState } from 'react'
import type { ActiveRec } from '@/lib/types'

interface Props {
  rec: ActiveRec
  onComplete: () => void
  onAttempt: (percent: number) => void
  onDismiss: () => void
}

const confidenceLabel: Record<ActiveRec['confidence'], string> = {
  plausible: 'Plausible',
  stretch: 'Stretch',
  aspirational: 'Aspirational',
}

const slotColor: Record<ActiveRec['slot'], string> = {
  comfort: 'text-good',
  stretch: 'text-warn',
  reach:   'text-bad',
}

export function RecCard({ rec, onComplete, onAttempt, onDismiss }: Props) {
  const ytQ = encodeURIComponent(`geometry dash ${rec.levelName} verification`)
  const [attempting, setAttempting] = useState(false)
  const [pct, setPct] = useState(50)

  // Bump quality if available — mqdefault is fine, but hqdefault renders better at card width.
  const thumb = rec.thumbnailUrl?.replace('/mqdefault.jpg', '/hqdefault.jpg') ?? null
  return (
    <div className="bg-panel border border-line rounded overflow-hidden flex flex-col gap-3">
      {thumb ? (
        <img
          src={thumb} alt=""
          className="w-full aspect-video object-cover bg-bg"
        />
      ) : (
        <div className="w-full aspect-video bg-bg border-b border-line/50" />
      )}
      <div className="px-4 pt-1 flex items-center justify-between">
        <span className={`text-xs font-mono uppercase tracking-wide ${slotColor[rec.slot]}`}>
          {rec.slot}
        </span>
        <span className="text-[10px] uppercase text-mute">{confidenceLabel[rec.confidence]}</span>
      </div>
      <div className="px-4">
        <div className="font-medium text-ink leading-tight">{rec.levelName}</div>
        <div className="text-[11px] text-mute font-mono flex items-center gap-2">
          <span>id {rec.gdLevelId}</span>
          {rec.aredlPosition !== null && (
            <span className="text-accent">· AREDL #{rec.aredlPosition}</span>
          )}
        </div>
      </div>
      <p className="text-sm text-mute leading-snug px-4">{rec.reasoning}</p>
      {attempting ? (
        <div className="space-y-2 mt-auto px-4 pb-4 pt-2">
          <div className="text-[11px] text-mute">best so far: <span className="text-ink font-mono">{pct}%</span></div>
          <input
            type="range" min={0} max={100} value={pct}
            onChange={e => setPct(Number(e.target.value))}
            className="w-full accent-accent"
          />
          <div className="flex gap-2">
            <button
              onClick={() => { onAttempt(pct); setAttempting(false) }}
              className="flex-1 text-xs py-1.5 bg-accent text-bg rounded hover:opacity-90"
            >save {pct}%</button>
            <button
              onClick={() => setAttempting(false)}
              className="flex-1 text-xs py-1.5 border border-line text-mute rounded hover:text-ink"
            >cancel</button>
          </div>
        </div>
      ) : (
        <div className="flex gap-1 mt-auto px-4 pb-4 pt-2">
          <button
            onClick={onComplete}
            className="flex-1 text-xs py-1.5 bg-accent text-bg rounded hover:opacity-90"
          >beat</button>
          <button
            onClick={() => setAttempting(true)}
            className="flex-1 text-xs py-1.5 border border-line text-mute rounded hover:text-ink"
          >tried</button>
          <button
            onClick={onDismiss}
            className="flex-1 text-xs py-1.5 border border-line text-mute rounded hover:text-ink"
          >skip</button>
          <a
            href={`https://www.youtube.com/results?search_query=${ytQ}`}
            target="_blank" rel="noreferrer"
            className="text-xs py-1.5 px-2 border border-line text-mute rounded hover:text-ink"
          >YT</a>
        </div>
      )}
    </div>
  )
}
