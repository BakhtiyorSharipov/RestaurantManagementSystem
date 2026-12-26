import { Navigate, Outlet } from 'react-router-dom'
import type { EmployeeRole } from '../../features/authentication/types/employee.types'
import { getDefaultRoute } from '../../features/authentication/utils/employeeRole.utils'

import { useAuth } from '../providers/AuthProvider'

function LoadingPage() {
    return (
        <div className="flex min-h-screen items-center justify-center bg-background text-text-primary">
            Loading...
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
