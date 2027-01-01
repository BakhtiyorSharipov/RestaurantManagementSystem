import { Navigate, Outlet } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import type { EmployeeRole } from '../../features/authentication/types/employee.types'
import { getDefaultRoute } from '../../features/authentication/utils/employeeRole.utils'

import { useAuth } from '../providers/AuthProvider'

function LoadingPage() {
    const { t } = useTranslation()
    const { isServerUnreachable } = useAuth()

    return (
        <div className="flex min-h-screen flex-col items-center justify-center gap-2 bg-background px-6 text-center text-text-primary">
            <span>{t('common.loading')}</span>
            {/* The session is kept; sign-in is retried until the server answers. */}
            {isServerUnreachable && (
                <span className="text-sm text-text-secondary">
                    {t('auth.serverUnreachable')}
                </span>
            )}
        </div>
    )
}

export function ProtectedRoute() {
    const { isAuthenticated, isLoading } = useAuth()

    if (isLoading) {
        return <LoadingPage />
    }

    return isAuthenticated ? <Outlet /> : <Navigate to="/login" replace />
}

export function GuestRoute() {
    const { isAuthenticated, isLoading, employee } = useAuth()

    if (isLoading) {
        return <LoadingPage />
    }

    if (isAuthenticated && employee) {
        return <Navigate to={getDefaultRoute(employee.role)} replace />
    }

    return <Outlet />
}

interface RoleProtectedRouteProps {
    allowedRoles: EmployeeRole[]
}

export function RoleProtectedRoute({ allowedRoles }: RoleProtectedRouteProps) {
    const { employee } = useAuth()

    if (!employee) {
        return <Navigate to="/login" replace />
    }

    if (!allowedRoles.includes(employee.role)) {
        return <Navigate to={getDefaultRoute(employee.role)} replace />
    }

    return <Outlet />
}

export function HomeRedirect() {
    const { employee } = useAuth()

    if (!employee) {
        return <Navigate to="/login" replace />
    }

    return <Navigate to={getDefaultRoute(employee.role)} replace />
}
