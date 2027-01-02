
import { useEffect, useState } from 'react'
import {
    LayoutDashboard,
    ShoppingCart,
    ChefHat,
    Package,
    Tags,
    Users,
    Wallet,
    FileBarChart,
    Settings,
    LogOut,
    Menu,
    X,
    Sun,
    Moon,
    Utensils,
    Languages,
    Clock3,
    Contact,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { getImageUrl } from '../../utils/imageUtils'
import { useAuth } from '../../app/providers/AuthProvider'
import { useTheme } from '../../app/providers/ThemeProvider'
import { useRestaurantSettings } from '../../app/providers/RestaurantSettingsProvider'
import WeatherWidget from '../../features/weather/components/WeatherWidget'
import SessionExpiryBanner from '../status/SessionExpiryBanner'

interface NavigationItem {
    label: string
    path: string
    icon: typeof LayoutDashboard
    roles: string[]
}

const navigationItems: NavigationItem[] = [
    {
        label: 'navigation.dashboard',
        path: '/admin',
        icon: LayoutDashboard,
        roles: ['SystemAdmin', 'Admin'],
    },
    {
        label: 'navigation.cashier',
        path: '/cashier',
        icon: ShoppingCart,
        roles: ['SystemAdmin', 'Admin', 'Cashier'],
    },
    {
        label: 'navigation.orders',
        path: '/orders',
        icon: Package,
        roles: ['SystemAdmin', 'Admin', 'Cashier'],
    },
    {
        label: 'navigation.kitchen',
        path: '/kitchen',
        icon: ChefHat,
        roles: ['SystemAdmin', 'Admin', 'Cook'],
    },
    {
        label: 'navigation.products',
        path: '/admin/products',
        icon: Package,
        roles: ['SystemAdmin', 'Admin'],
    },
    {
        label: 'navigation.categories',
        path: '/admin/categories',
        icon: Tags,
        roles: ['SystemAdmin', 'Admin'],
    },
    {
        label: 'navigation.employees',
        path: '/employees',
        icon: Users,
        roles: ['SystemAdmin', 'Admin'],
    },
    {
        label: 'navigation.customers',
        path: '/admin/customers',
        icon: Contact,
        roles: ['SystemAdmin', 'Admin'],
    },
    {
        label: 'navigation.expenses',
        path: '/admin/expenses',
        icon: Wallet,
        roles: ['SystemAdmin', 'Admin'],
    },
    {
        label: 'navigation.reports',
        path: '/admin/reports',
        icon: FileBarChart,
        roles: ['SystemAdmin', 'Admin'],
    },
    {
        label: 'navigation.settings',
        path: '/settings',
        icon: Settings,
        roles: ['SystemAdmin', 'Admin'],
    },
]

function AppLayout() {
    const { employee, logout } = useAuth()
    const { theme, toggleTheme } = useTheme()
    const { settings } = useRestaurantSettings()
    const { t, i18n } = useTranslation()
    const navigate = useNavigate()
    const location = useLocation()

    const [isSidebarOpen, setIsSidebarOpen] = useState(false)
    const [currentTime, setCurrentTime] = useState(new Date())

    const isCashierPage = location.pathname === '/cashier'

    const restaurantName = settings?.restaurantName || 'Restaurant'
    const logoUrl = getImageUrl(settings?.logoUrl)

    const locale =
        i18n.language === 'tg'
            ? 'tg-TJ'
            : i18n.language === 'ru'
                ? 'ru-RU'
                : 'en-US'

    useEffect(() => {
        const intervalId = window.setInterval(() => {
            setCurrentTime(new Date())
        }, 1000)

        return () => window.clearInterval(intervalId)
    }, [])

    const filteredNavigation = navigationItems.filter((item) =>
        item.roles.includes(employee?.role ?? ''),
    )

    const handleLogout = () => {
        // The cashier screen marks an order it created but has not been paid yet.
        const unpaid = sessionStorage.getItem('rms:unpaidOrder')

        if (unpaid && !window.confirm(t('cashier.confirmLogoutUnpaid', { orderNumber: unpaid }))) {
            return
        }

        logout()
        navigate('/login', { replace: true })
    }

    return (
        <div className="flex h-screen overflow-hidden bg-background text-text-primary">
            {isSidebarOpen && (
                <div
                    className="fixed inset-0 z-40 bg-black/50 lg:hidden"
                    onClick={() => setIsSidebarOpen(false)}
                />
            )}

            <aside
                className={`fixed inset-y-0 left-0 z-50 flex w-64 flex-col border-r border-black/10 bg-surface transition-transform duration-300 lg:static lg:translate-x-0 ${
                    isSidebarOpen ? 'translate-x-0' : '-translate-x-full'
                }`}
            >
                <div className="flex h-20 shrink-0 items-center justify-between border-b border-black/10 px-5">
                    <div className="flex min-w-0 items-center gap-3">
                        {logoUrl ? (
                            <img
                                src={logoUrl}
                                alt={restaurantName}
                                className="h-10 w-10 shrink-0 rounded-xl object-cover"
                            />
                        ) : (
                            <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-brand-yellow text-black">
                                <Utensils size={22} />
                            </div>
                        )}

                        <div className="min-w-0">
                            <h1 className="truncate font-black tracking-tight text-brand-yellow">
                                {restaurantName}
                            </h1>
                            <p className="text-xs text-text-secondary">
                                {t('app.description')}
                            </p>
                        </div>
                    </div>

                    <button
                        onClick={() => setIsSidebarOpen(false)}
                        className="lg:hidden"
                    >
                        <X size={20} />
                    </button>
                </div>

                <nav className="min-h-0 flex-1 space-y-1 overflow-y-auto p-4">
                    {filteredNavigation.map((item) => {
                        const Icon = item.icon

                        return (
                            <NavLink
                                key={item.path}
                                to={item.path}
                                end={item.path === '/admin'}
                                onClick={() => setIsSidebarOpen(false)}
                                className={({ isActive }) =>
                                    `flex items-center gap-3 rounded-lg px-3 py-3 text-sm font-medium transition ${
                                        isActive
                                            ? 'bg-brand-yellow text-black'
                                            : 'text-text-secondary hover:bg-surface-light hover:text-text-primary'
                                    }`
                                }
                            >
                                <Icon size={19} />
                                {t(item.label)}
                            </NavLink>
                        )
                    })}
                </nav>

                <div className="shrink-0 border-t border-black/10 p-4">
                    <div className="mb-4 flex items-center gap-3">
                        <div className="flex h-10 w-10 items-center justify-center rounded-full bg-brand-yellow font-bold text-black">
                            {employee?.fullName.charAt(0).toUpperCase()}
                        </div>

                        <div className="min-w-0 flex-1">
                            <p className="truncate text-sm font-semibold">
                                {employee?.fullName}
                            </p>
                            <p className="text-xs text-text-secondary">
                                {employee?.role}
                            </p>
                        </div>
                    </div>

                    <button
                        onClick={handleLogout}
                        className="flex w-full items-center gap-3 rounded-lg px-3 py-2 text-sm text-red-500 transition hover:bg-red-500/10"
                    >
                        <LogOut size={18} />
                        {t('navigation.logout')}
                    </button>
                </div>
            </aside>

            <div className="flex min-h-0 min-w-0 flex-1 flex-col overflow-hidden">
                <header className="flex min-h-16 shrink-0 items-center justify-between gap-3 border-b border-black/10 bg-surface px-4 sm:px-6">
                    <div className="flex min-w-0 items-center gap-3">
                        <button
                            onClick={() => setIsSidebarOpen(true)}
                            className="rounded-lg p-2 hover:bg-surface-light lg:hidden"
                        >
                            <Menu size={22} />
                        </button>

                        <div className="flex min-w-0 items-center gap-2">
                            {logoUrl && (
                                <img
                                    src={logoUrl}
                                    alt=""
                                    className="h-8 w-8 rounded-lg object-cover"
                                />
                            )}
                            <span className="truncate font-semibold">
                                {restaurantName}
                            </span>
                        </div>
                    </div>

                    <div className="flex shrink-0 items-center gap-2 sm:gap-4">
                        {settings?.isClockEnabled && (
                            <div className="hidden items-center gap-2 text-sm sm:flex">
                                <Clock3
                                    size={18}
                                    className="text-text-secondary"
                                />
                                <time>
                                    {currentTime.toLocaleTimeString(locale, {
                                        timeZone: 'Asia/Dushanbe',
                                        hour: '2-digit',
                                        minute: '2-digit',
                                        second: '2-digit',
                                        hour12: false,
                                    })}
                                </time>
                            </div>
                        )}

                        {settings?.isWeatherEnabled && settings.weatherLocation && (
                            <WeatherWidget location={settings.weatherLocation} />
                        )}

                        <div className="flex items-center gap-1">
                            <Languages
                                size={18}
                                className="hidden text-text-secondary sm:block"
                            />

                            <select
                                value={i18n.language}
                                onChange={(event) =>
                                    i18n.changeLanguage(event.target.value)
                                }
                                className="max-w-24 rounded-lg bg-surface-light px-2 py-2 text-sm outline-none"
                            >
                                <option value="tg">Тоҷикӣ</option>
                                <option value="ru">Русский</option>
                                <option value="en">English</option>
                            </select>
                        </div>

                        <button
                            onClick={toggleTheme}
                            className="rounded-lg p-2 transition hover:bg-surface-light"
                        >
                            {theme === 'dark' ? (
                                <Sun size={19} />
                            ) : (
                                <Moon size={19} />
                            )}
                        </button>
                    </div>
                </header>

                <main
                    className={`min-h-0 flex-1 p-4 sm:p-6 ${
                        isCashierPage
                            ? 'overflow-hidden'
                            : 'overflow-y-auto'
                    }`}
                >
                    <Outlet />
                    <SessionExpiryBanner />
                </main>
            </div>
        </div>
    )
}

export default AppLayout
