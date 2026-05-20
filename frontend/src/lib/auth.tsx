import { createContext, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { api, setToken as persistToken } from './api'

interface AuthState {
  userId: number | null
  email: string | null
  token: string | null
  loading: boolean
  login: (email: string, password: string) => Promise<void>
  register: (email: string, password: string) => Promise<void>
  logout: () => void
}

const AuthCtx = createContext<AuthState | null>(null)


function readStoredUser(): { userId: number; email: string } | null {
  const raw = localStorage.getItem('gd_user')
  if (!raw) return null
  try { return JSON.parse(raw) } catch { return null }
}

function writeStoredUser(u: { userId: number; email: string } | null) {
  if (u) localStorage.setItem('gd_user', JSON.stringify(u))
  else   localStorage.removeItem('gd_user')
}


export function AuthProvider({ children }: { children: ReactNode }) {
  const [userId, setUserId] = useState<number | null>(null)
  const [email,  setEmail]  = useState<string | null>(null)
  const [token,  setTok]    = useState<string | null>(localStorage.getItem('gd_token'))

  useEffect(() => {
    const u = readStoredUser()
    if (u) { setUserId(u.userId); setEmail(u.email) }
  }, [])

  const handle = async (resp: import('./types').AuthResponse) => {
    persistToken(resp.token)
    writeStoredUser({ userId: resp.userId, email: resp.email })
    setTok(resp.token); setUserId(resp.userId); setEmail(resp.email)
  }

  const value: AuthState = useMemo(() => ({
    userId, email, token, loading: false,
    login:    async (e, p) => handle(await api.login(e, p)),
    register: async (e, p) => handle(await api.register(e, p)),
    logout: () => {
      persistToken(null); writeStoredUser(null)
      setTok(null); setUserId(null); setEmail(null)
    },
  }), [userId, email, token])

  return <AuthCtx.Provider value={value}>{children}</AuthCtx.Provider>
}


export function useAuth() {
  const v = useContext(AuthCtx)
  if (!v) throw new Error('useAuth must be used inside AuthProvider')
  return v
}
