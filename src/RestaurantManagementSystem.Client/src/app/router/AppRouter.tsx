import { RecoveryPage } from '../../AppBoundary'

import { Navigate, createBrowserRouter, type RouteObject } from 'react-router-dom'

import { GuestRoute, HomeRedirect, ProtectedRoute, RoleProtectedRoute } from './RouteGuards'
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
import CustomersPage from '../../features/customers/pages/CustomersPage'

const routes: RouteObject[] = [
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
                        element: (
                            <RoleProtectedRoute
                                allowedRoles={['SystemAdmin', 'Admin']}
                            />
                        ),
                        children: [
                            {
                                // Restaurant settings are for owners, as in the menu and the API.
                                path: '/settings',
                                element: <SettingsPage />,
                            },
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
                                path: '/admin/customers',
                                element: <CustomersPage />,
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
]

export const router = createBrowserRouter([
    { errorElement: <RecoveryPage />, children: routes },
])
