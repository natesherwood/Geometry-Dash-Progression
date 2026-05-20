import { Link, NavLink, Outlet, useNavigate } from 'react-router-dom'
import { useAuth } from '@/lib/auth'

export function Layout() {
  const { email, logout } = useAuth()
  const nav = useNavigate()

  return (
    <div className="min-h-screen flex flex-col bg-bg text-ink">
      <header className="border-b border-line bg-panel">
        <div className="max-w-5xl mx-auto flex items-center px-4 h-14 gap-6">
          <Link to="/" className="font-mono font-semibold text-accent">gd-coach</Link>
          <nav className="flex gap-4 text-sm">
            <NavTab to="/">Dashboard</NavTab>
            <NavTab to="/tracker">Tracker</NavTab>
            <NavTab to="/profile">Profile</NavTab>
            <NavTab to="/aredl">AREDL</NavTab>
          </nav>
          <div className="ml-auto flex items-center gap-3 text-xs text-mute">
            {email && <span className="font-mono">{email}</span>}
            <button
              onClick={() => { logout(); nav('/login') }}
              className="px-2 py-1 border border-line rounded hover:bg-panel2"
            >sign out</button>
          </div>
        </div>
      </header>
      <main className="flex-1 max-w-5xl mx-auto w-full px-4 py-6">
        <Outlet />
      </main>
    </div>
  )
}


function NavTab({ to, children }: { to: string; children: React.ReactNode }) {
  return (
    <NavLink
      to={to}
      end
      className={({ isActive }) =>
        `${isActive ? 'text-ink border-accent' : 'text-mute border-transparent hover:text-ink'}
         border-b-2 -mb-px pb-2`}
    >{children}</NavLink>
  )
}
