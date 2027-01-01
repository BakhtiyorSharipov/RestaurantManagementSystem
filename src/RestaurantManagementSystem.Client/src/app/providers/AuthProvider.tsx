import {
    createContext,
    useCallback,
    useContext,
    useEffect,
    useState,
    type ReactNode,
} from 'react'
import { isAxiosError } from 'axios'

import authenticationApi from '../../services/api/authenticationApi'
import { AUTH_SESSION_EXPIRED_EVENT } from '../../services/api/apiClient'
import { stopRestaurantHub } from '../../services/signalr/restaurantHub'

import type {
    EmployeeDto,
    LoginRequest,
} from '../../features/authentication/types/authentication.types'

interface AuthContextType {
    employee: EmployeeDto | null
    accessToken: string | null
    isAuthenticated: boolean
    isLoading: boolean
    /** True while the server cannot be reached during sign-in restore; it is retried. */
    isServerUnreachable: boolean
    login: (request: LoginRequest) => Promise<EmployeeDto>
    logout: () => void
    /** Replaces the token with a fresh one ("Stay signed in"). */
    extendSession: () => Promise<void>
}

const AuthContext = createContext<AuthContextType | undefined>(undefined)

const TOKEN_KEY = 'accessToken'
// Local time when the token expires, measured from when this device received it.
const EXPIRES_KEY = 'accessTokenExpiresAtLocal'
const RESTORE_RETRY_MS = 5000

interface AuthProviderProps {
    children: ReactNode
}

function readClaims(token: string): { exp?: number; iat?: number } | null {
    try {
        const payload = token.split('.')[1]

        if (!payload) {
            return null
        }

        const base64 = payload
            .replace(/-/g, '+')
            .replace(/_/g, '/')

        return JSON.parse(window.atob(base64)) as { exp?: number; iat?: number }
    } catch {
        return null
    }
}

/**
 * Restaurants are offline, so tablet clocks drift. Using the token's lifetime (exp - iat)
 * from the moment it arrived avoids treating a fresh token as expired on a wrong clock.
 */
function localExpiry(token: string): number | null {
    const claims = readClaims(token)

    if (typeof claims?.exp !== 'number') {
        return null
    }

    // Tokens from older API versions have no iat; fall back to the device clock.
    return typeof claims.iat === 'number'
        ? Date.now() + (claims.exp - claims.iat) * 1000
        : claims.exp * 1000
}

/** When the current session ends, on this device's clock (ms), or null when signed out. */
// eslint-disable-next-line react-refresh/only-export-components
export function getSessionEndsAt(): number | null {
    const value = Number(sessionStorage.getItem(EXPIRES_KEY))
    return Number.isFinite(value) && value > 0 ? value : null
}

function clearStoredSession() {
    sessionStorage.removeItem(TOKEN_KEY)
    sessionStorage.removeItem(EXPIRES_KEY)
}

export function AuthProvider({ children }: AuthProviderProps) {
    const [employee, setEmployee] = useState<EmployeeDto | null>(null)

    const [accessToken, setAccessToken] = useState<string | null>(
        sessionStorage.getItem(TOKEN_KEY),
    )

    const [isLoading, setIsLoading] = useState(
        () => sessionStorage.getItem(TOKEN_KEY) !== null,
    )

    const [isServerUnreachable, setIsServerUnreachable] = useState(false)

    const endSession = useCallback(() => {
        clearStoredSession()
        setAccessToken(null)
        setEmployee(null)
        setIsLoading(false)
        setIsServerUnreachable(false)
        // The live connection still carries the old account's groups.
        void stopRestaurantHub()
    }, [])

    // Restore the signed-in employee after a page reload. Only a 401 ends the session;
    // a network error or 502 while the API restarts is retried, so devices stay signed in.
    useEffect(() => {
        if (!accessToken || employee) {
            return
        }

        let cancelled = false
        let retryTimer: number | undefined

        const restoreSession = async () => {
            try {
                const currentEmployee =
                    await authenticationApi.getCurrentUser()

                if (cancelled) {
                    return
                }

                setEmployee(currentEmployee)
                setIsServerUnreachable(false)
                setIsLoading(false)
            } catch (error) {
                if (cancelled) {
                    return
                }

                if (isAxiosError(error) && error.response?.status === 401) {
                    endSession()
                    return
                }

                setIsServerUnreachable(true)
                retryTimer = window.setTimeout(() => {
                    void restoreSession()
                }, RESTORE_RETRY_MS)
            }
        }

        void restoreSession()

        return () => {
            cancelled = true
            window.clearTimeout(retryTimer)
        }
    }, [accessToken, employee, endSession])

    useEffect(() => {
        window.addEventListener(AUTH_SESSION_EXPIRED_EVENT, endSession)

        return () => {
            window.removeEventListener(AUTH_SESSION_EXPIRED_EVENT, endSession)
        }
    }, [endSession])

    // Sign out when the token runs out, counted on this device's own clock.
    useEffect(() => {
        if (!accessToken) {
            return
        }

        let expiresAt = Number(sessionStorage.getItem(EXPIRES_KEY))

        if (!Number.isFinite(expiresAt) || expiresAt <= 0) {
            const computed = localExpiry(accessToken)

            if (computed === null) {
                return
            }

            expiresAt = computed
            sessionStorage.setItem(EXPIRES_KEY, String(expiresAt))
        }

        const timeoutId = window.setTimeout(
            endSession,
            Math.max(0, expiresAt - Date.now()),
        )

        return () => {
            window.clearTimeout(timeoutId)
        }
    }, [accessToken, endSession])

    const login = async (
        request: LoginRequest,
    ): Promise<EmployeeDto> => {
        const response = await authenticationApi.login(request)

        // A connection opened before login (or by another account) has the wrong groups.
        await stopRestaurantHub()

        sessionStorage.setItem(TOKEN_KEY, response.accessToken)

        const expiresAt = localExpiry(response.accessToken)

        if (expiresAt !== null) {
            sessionStorage.setItem(EXPIRES_KEY, String(expiresAt))
        }

        setAccessToken(response.accessToken)
        setEmployee(response.employee)
        setIsServerUnreachable(false)
        setIsLoading(false)

        return response.employee
    }

    const extendSession = async () => {
        const response = await authenticationApi.refresh()

        sessionStorage.setItem(TOKEN_KEY, response.accessToken)

        const expiresAt = localExpiry(response.accessToken)

        if (expiresAt !== null) {
            sessionStorage.setItem(EXPIRES_KEY, String(expiresAt))
        }

        // Restarts the sign-out timer with the new expiry. The live connection keeps running:
        // it is the same account, and it reads the new token when it next reconnects.
        setAccessToken(response.accessToken)
    }

    return (
        <AuthContext.Provider
            value={{
                employee,
                accessToken,
                isAuthenticated:
                    employee !== null && accessToken !== null,
                isLoading,
                isServerUnreachable,
                login,
                logout: endSession,
                extendSession,
            }}
        >
            {children}
        </AuthContext.Provider>
    )
}

// eslint-disable-next-line react-refresh/only-export-components
export function useAuth() {
    const context = useContext(AuthContext)

    if (!context) {
        throw new Error(
            'useAuth must be used within an AuthProvider',
        )
    }

    return context
}
