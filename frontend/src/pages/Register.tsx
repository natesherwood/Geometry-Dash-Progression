import { useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { useAuth } from '@/lib/auth'

export function Register() {
  const { register } = useAuth()
  const nav = useNavigate()
  const [email, setEmail] = useState('')
  const [pw, setPw] = useState('')
  const [err, setErr] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function submit(e: React.FormEvent) {
    e.preventDefault()
    setErr(null); setBusy(true)
    try { await register(email, pw); nav('/') }
    catch (e: unknown) {
      const msg = e instanceof Error ? e.message : ''
      setErr(msg.includes('409') ? 'Email already in use' : 'Could not create account')
    }
    finally { setBusy(false) }
  }

  return (
    <div className="min-h-screen flex items-center justify-center bg-bg">
      <form onSubmit={submit} className="w-80 p-6 bg-panel border border-line rounded space-y-4">
        <div className="font-mono text-accent text-lg">gd-coach</div>
        <h1 className="text-xl">Create account</h1>
        {err && <div className="text-bad text-sm">{err}</div>}
        <label className="block text-sm">
          <span className="block text-mute mb-1">email</span>
          <input
            type="email" autoComplete="email" required value={email}
            onChange={e => setEmail(e.target.value)}
            className="w-full px-3 py-2 bg-bg border border-line rounded text-ink focus:outline-none focus:border-accent"
          />
        </label>
        <label className="block text-sm">
          <span className="block text-mute mb-1">password (min 8)</span>
          <input
            type="password" autoComplete="new-password" required minLength={8} value={pw}
            onChange={e => setPw(e.target.value)}
            className="w-full px-3 py-2 bg-bg border border-line rounded text-ink focus:outline-none focus:border-accent"
          />
        </label>
        <button
          disabled={busy}
          className="w-full py-2 bg-accent text-bg rounded font-medium disabled:opacity-50"
        >{busy ? 'creating…' : 'create account'}</button>
        <div className="text-xs text-mute text-center">
          have an account? <Link to="/login" className="text-accent">sign in</Link>
        </div>
      </form>
    </div>
  )
}
