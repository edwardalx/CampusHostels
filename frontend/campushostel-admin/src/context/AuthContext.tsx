import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'
import {
  changeManagerPassword,
  fetchCurrentManager,
  getStoredManagerToken,
  loginManager,
  logoutManager,
} from '../services/ManagerAuthService'
import type {
  ManagerLoginCredentials,
  ManagerPasswordChangePayload,
  ManagerProfile,
} from '../type/manager'

interface AuthContextValue {
  manager: ManagerProfile | null
  isLoading: boolean
  login: (credentials: ManagerLoginCredentials) => Promise<void>
  logout: () => void
  changePassword: (payload: ManagerPasswordChangePayload) => Promise<void>
}

const AuthContext = createContext<AuthContextValue | undefined>(undefined)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [manager, setManager] = useState<ManagerProfile | null>(null)
  const [isLoading, setIsLoading] = useState(true)

  useEffect(() => {
    const token = getStoredManagerToken()
    if (!token) {
      setIsLoading(false)
      return
    }

    fetchCurrentManager()
      .then(setManager)
      .catch(() => {
        void logoutManager()
        setManager(null)
      })
      .finally(() => setIsLoading(false))
  }, [])

  async function login(credentials: ManagerLoginCredentials) {
    await loginManager(credentials)
    const profile = await fetchCurrentManager()
    setManager(profile)
  }

  function logout() {
    void logoutManager()
    setManager(null)
  }

  async function changePassword(payload: ManagerPasswordChangePayload) {
    await changeManagerPassword(payload)
    const profile = await fetchCurrentManager()
    setManager(profile)
  }

  return (
    <AuthContext.Provider value={{ manager, isLoading, login, logout, changePassword }}>
      {children}
    </AuthContext.Provider>
  )
}

export function useAuth() {
  const context = useContext(AuthContext)
  if (!context) throw new Error('useAuth must be used within an AuthProvider')
  return context
}
