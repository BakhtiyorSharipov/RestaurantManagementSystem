
import {
    createContext,
    useContext,
    useEffect,
    useState,
    type ReactNode,
} from 'react'

import authenticationApi from '../../services/api/authenticationApi'
import { AUTH_SESSION_EXPIRED_EVENT } from '../../services/api/apiClient'

import type {
    EmployeeDto,
    LoginRequest,
} from '../../features/authentication/types/authentication.types'

interface AuthContextType {
    employee: EmployeeDto | null
    accessToken: string | null
    isAuthenticated: boolean
    isLoading: boolean
    login: (request: LoginRequest) => Promise<EmployeeDto>
    logout: () => void
}

const AuthContext = createContext<AuthContextType | undefined>(undefined)

const TOKEN_KEY = 'accessToken'

interface AuthProviderProps {
    children: ReactNode
}

function getTokenExpiration(token: string): number | null {
    try {
        const payload = token.split('.')[1]

        if (!payload) {
            return null
        }

        const base64 = payload
            .replace(/-/g, '+')
            .replace(/_/g, '/')

        const decoded = JSON.parse(
            window.atob(base64),
        ) as { exp?: number }

        return typeof decoded.exp === 'number'
            ? decoded.exp * 1000
            : null
    } catch {
        return null
    }
}

export function AuthProvider({ children }: AuthProviderProps) {
    const [employee, setEmployee] = useState<EmployeeDto | null>(null)

    const [accessToken, setAccessToken] = useState<string | null>(
        sessionStorage.getItem(TOKEN_KEY),
    )

    const [isLoading, setIsLoading] = useState(true)

    useEffect(() => {
        const restoreSession = async () => {
            if (!accessToken) {
                setIsLoading(false)
                return
            }

            try {
                const currentEmployee =
                    await authenticationApi.getCurrentUser()

                setEmployee(currentEmployee)
            } catch {
                sessionStorage.removeItem(TOKEN_KEY)
                setAccessToken(null)
                setEmployee(null)
            } finally {
                setIsLoading(false)
            }
        }

        void restoreSession()
    }, [accessToken])

    useEffect(() => {
        const handleSessionExpired = () => {
            sessionStorage.removeItem(TOKEN_KEY)
            setAccessToken(null)
            setEmployee(null)
            setIsLoading(false)
        }

        window.addEventListener(
            AUTH_SESSION_EXPIRED_EVENT,
            handleSessionExpired,
        )

        return () => {
            window.removeEventListener(
                AUTH_SESSION_EXPIRED_EVENT,
                handleSessionExpired,
            )
        }
    }, [])

    useEffect(() => {
        if (!accessToken) {
            return
        }

        const expiration = getTokenExpiration(accessToken)

        if (expiration === null) {
            return
        }

        const remainingTime = expiration - Date.now()

        if (remainingTime <= 0) {
            sessionStorage.removeItem(TOKEN_KEY)
            setAccessToken(null)
            setEmployee(null)
            return
        }

        const timeoutId = window.setTimeout(() => {
            sessionStorage.removeItem(TOKEN_KEY)
            setAccessToken(null)
            setEmployee(null)
        }, remainingTime)

        return () => {
            window.clearTimeout(timeoutId)
        }
    }, [accessToken])

    const login = async (
        request: LoginRequest,
    ): Promise<EmployeeDto> => {
        const response = await authenticationApi.login(request)

        sessionStorage.setItem(TOKEN_KEY, response.accessToken)

        setAccessToken(response.accessToken)
        setEmployee(response.employee)

        return response.employee
    }

    const logout = () => {
        sessionStorage.removeItem(TOKEN_KEY)
        setAccessToken(null)
        setEmployee(null)
    }

    return (
        <AuthContext.Provider
            value={{
                employee,
                accessToken,
                isAuthenticated:
                    employee !== null && accessToken !== null,
                isLoading,
                login,
                logout,
            }}
        >
            {children}
        </AuthContext.Provider>
    )
}

export function useAuth() {
    const context = useContext(AuthContext)

    if (!context) {
        throw new Error(
            'useAuth must be used within an AuthProvider',
        )
    }

    return context
}
