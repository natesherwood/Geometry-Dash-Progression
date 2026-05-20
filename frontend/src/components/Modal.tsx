import { type ReactNode, useEffect } from 'react'

interface Props {
  open: boolean
  onClose: () => void
  title?: string
  children: ReactNode
}

export function Modal({ open, onClose, title, children }: Props) {
  useEffect(() => {
    if (!open) return
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [open, onClose])

  if (!open) return null

  return (
    <div
      className="fixed inset-0 bg-bg/80 backdrop-blur-sm z-50 flex items-start justify-center pt-16 px-4"
      onClick={onClose}
    >
      <div
        onClick={e => e.stopPropagation()}
        className="w-full max-w-lg bg-panel border border-line rounded shadow-xl"
      >
        <div className="flex items-center justify-between px-4 py-3 border-b border-line">
          <div className="font-medium">{title}</div>
          <button
            onClick={onClose}
            className="text-mute hover:text-ink text-sm"
          >close</button>
        </div>
        <div className="p-4">{children}</div>
      </div>
    </div>
  )
}
