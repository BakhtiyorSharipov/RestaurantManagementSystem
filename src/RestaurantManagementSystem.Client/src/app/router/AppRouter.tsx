
import { Navigate, Outlet, createBrowserRouter } from 'react-router-dom'

import type { EmployeeRole } from '../../features/authentication/types/employee.types'
import { getDefaultRoute } from '../../features/authentication/utils/employeeRole.utils'

import LoginPage from '../../features/authentication/pages/LoginPage'
import AppLayout from '../../components/layout/AppLayout'

import CashierPage from '../../features/cashier/pages/CashierPage'
import OrdersPage from '../../features/orders/pages/OrdersPage'
import OrderDetailsPage from '../../features/orders/pages/OrderDetailsPage'
import KitchenPage from '../../features/kitchen/pages/KitchenPage'
import HallPage from '../../features/hall/pages/HallPage'
import DashboardPage from '../../features/dashboard/pages/DashboardPage'
import ProductsPage from '../../features/products/pages/ProductsPage'
import CategoriesPage from '../../features/categories/pages/CategoriesPage'
import EmployeesPage from '../../features/employees/pages/EmployeesPage'
import ExpensesPage from '../../features/expenses/pages/ExpensesPage'
import SettingsPage from '../../features/settings/pages/SettingsPage'
import ReportsPage from '../../features/reports/pages/ReportsPage'

import { useAuth } from '../providers/AuthProvider'

function LoadingPage() {
    return (
        <div className="flex min-h-screen items-center justify-center bg-background text-text-primary">
            Loading...
        </div>
    )
}

function ProtectedRoute() {
    const { isAuthenticated, isLoading } = useAuth()

    if (isLoading) {
        return <LoadingPage />
    }

    return isAuthenticated ? <Outlet /> : <Navigate to="/login" replace />
}

function GuestRoute() {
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

function RoleProtectedRoute({ allowedRoles }: RoleProtectedRouteProps) {
    const { employee } = useAuth()

    if (!employee) {
        return <Navigate to="/login" replace />
    }

    if (!allowedRoles.includes(employee.role)) {
        return <Navigate to={getDefaultRoute(employee.role)} replace />
    }

    return <Outlet />
}

function HomeRedirect() {
    const { employee } = useAuth()

    if (!employee) {
        return <Navigate to="/login" replace />
    }

    return <Navigate to={getDefaultRoute(employee.role)} replace />
}

export const router = createBrowserRouter([
    {
        element: <GuestRoute />,
        children: [
            {
                path: '/login',
                element: <LoginPage />,
            },
        ],
    },
    {
        element: <ProtectedRoute />,
        children: [
            {
                path: '/',
                element: <HomeRedirect />,
            },
            {
                element: <AppLayout />,
                children: [
                    {
                        path: '/settings',
                        element: <SettingsPage />,
                    },
                    {
                        element: (
                            <RoleProtectedRoute
                                allowedRoles={['SystemAdmin', 'Admin']}
                            />
                        ),
                        children: [
                            {
                                path: '/admin',
                                element: <DashboardPage />,
                            },
                            {
                                path: '/admin/products',
                                element: <ProductsPage />,
                            },
                            {
                                path: '/admin/categories',
                                element: <CategoriesPage />,
                            },
                            {
                                path: '/employees',
                                element: <EmployeesPage />,
                            },
                            {
                                path: '/admin/expenses',
                                element: <ExpensesPage />,
                            },
                            {
                                path: '/admin/reports',
                                element: <ReportsPage />,
                            },
                        ],
                    },
                    {
                        element: (
                            <RoleProtectedRoute
                                allowedRoles={['SystemAdmin', 'Admin', 'Cashier']}
                            />
                        ),
                        children: [
                            {
                                path: '/cashier',
                                element: <CashierPage />,
                            },
                            {
                                path: '/orders',
                                element: <OrdersPage />,
                            },
                            {
                                path: '/orders/:orderId',
                                element: <OrderDetailsPage />,
                            },
                        ],
                    },
                    {
                        element: (
                            <RoleProtectedRoute
                                allowedRoles={['SystemAdmin', 'Admin', 'Cook']}
                            />
                        ),
                        children: [
                            {
                                path: '/kitchen',
                                element: <KitchenPage />,
                            },
                        ],
                    },
                ],
            },
        ],
    },
    {
        path: '/hall',
        element: <HallPage />,
    },
    {
        path: '*',
        element: <Navigate to="/" replace />,
    },
])
