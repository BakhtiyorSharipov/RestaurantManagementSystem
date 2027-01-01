import { useCallback, useEffect, useRef, useState } from 'react'
import {
    CheckCircle,
    Clock3,
    CookingPot,
    Moon,
    RefreshCw,
    Sun,
    Utensils,
    Volume2,
    VolumeX,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'

import orderApi from '../../../services/api/orderApi'

import {
    startRestaurantHub,
    onHallOrderStatusChanged,
    onRestaurantHubReconnected,
} from '../../../services/signalr/restaurantHub'

import {
    enableNotificationSound,
    playNotificationSound,
    getNotificationSoundPreference,
    saveNotificationSoundPreference,
} from '../../../services/notifications/notificationSound'

import { useTheme } from '../../../app/providers/ThemeProvider'
import { useRestaurantSettings } from '../../../app/providers/RestaurantSettingsProvider'
import WeatherWidget from '../../weather/components/WeatherWidget'

import HallOrderCard from '../components/HallOrderCard'
import type { HallActiveOrderResponse } from '../types/hall.types'
import { getApiErrorMessage } from '../../../utils/apiError'
import SoundUnlockBanner from '../../../components/status/SoundUnlockBanner'

const FALLBACK_REFRESH_MS = 30000

const ORDER_STATUS = {
    Preparing: 2,
    Ready: 3,
} as const

export default function HallPage() {
    const { t, i18n } = useTranslation()
    const { settings } = useRestaurantSettings()
    const { theme, toggleTheme } = useTheme()

    const [orders, setOrders] = useState<HallActiveOrderResponse[]>([])
    const [isLoading, setIsLoading] = useState(true)
    const [isRefreshing, setIsRefreshing] = useState(false)
    const [isSoundEnabled, setIsSoundEnabled] = useState(
        getNotificationSoundPreference,
    )
    const [currentTime, setCurrentTime] = useState(new Date())
    const [error, setError] = useState<string | null>(null)

    // Read by the live-update handler, which is registered once.
    const isSoundEnabledRef = useRef(isSoundEnabled)

    useEffect(() => {
        isSoundEnabledRef.current = isSoundEnabled
    }, [isSoundEnabled])

    const locale =
        i18n.language === 'tg'
            ? 'tg-TJ'
            : i18n.language === 'ru'
                ? 'ru-RU'
                : 'en-US'

    // Several refreshes can overlap (events, reconnect, polling); only the newest may win.
    const latestRequestRef = useRef(0)

    const loadOrders = useCallback(async (showLoading = false) => {
        const requestId = ++latestRequestRef.current

        try {
            if (showLoading) {
                setIsLoading(true)
            } else {
                setIsRefreshing(true)
            }

            setError(null)

            const response = await orderApi.getActiveHallOrders()

            if (requestId !== latestRequestRef.current) {
                return
            }

            setOrders(response)
        } catch (err) {
            if (requestId !== latestRequestRef.current) {
                return
            }

            console.error('Failed to load hall orders:', err)

            setError(getApiErrorMessage(err, t('hall.errors.loadFailed')))
        } finally {
            if (requestId === latestRequestRef.current) {
                setIsLoading(false)
                setIsRefreshing(false)
            }
        }
    }, [t])

    const handleToggleSound = async () => {
        if (isSoundEnabled) {
            saveNotificationSoundPreference(false)
            setIsSoundEnabled(false)
            return
        }

        try {
            await enableNotificationSound()

            saveNotificationSoundPreference(true)
            setIsSoundEnabled(true)
        } catch (error) {
            console.error('Failed to enable hall notification sound:', error)
        }
    }

    useEffect(() => {
        if (!settings?.isClockEnabled) {
            return
        }

        const intervalId = window.setInterval(() => {
            setCurrentTime(new Date())
        }, 1000)

        return () => window.clearInterval(intervalId)
    }, [settings?.isClockEnabled])

    useEffect(() => {
        const initialLoad = window.setTimeout(() => void loadOrders(true), 0)

        // Safety net: even if live updates are down, the screen catches up within 30 seconds.
        const poll = window.setInterval(() => void loadOrders(), FALLBACK_REFRESH_MS)

        const unsubscribeStatusChanged = onHallOrderStatusChanged(
            (notification) => {
                if (isSoundEnabledRef.current) {
                    if (notification.status === ORDER_STATUS.Preparing) {
                        void playNotificationSound('new-order')
                    }

                    if (notification.status === ORDER_STATUS.Ready) {
                        void playNotificationSound('order-ready')
                    }
                }

                void loadOrders()
            },
        )

        const unsubscribeReconnected = onRestaurantHubReconnected(() => {
            void loadOrders()
        })

        void startRestaurantHub().catch((err) => {
            console.error('Failed to connect to restaurant hub:', err)
        })

        return () => {
            window.clearTimeout(initialLoad)
            window.clearInterval(poll)
            unsubscribeStatusChanged()
            unsubscribeReconnected()
        }
    }, [loadOrders])

    const preparingOrders = orders.filter(
        (order) => order.status === ORDER_STATUS.Preparing,
    )

    const readyOrders = orders.filter(
        (order) => order.status === ORDER_STATUS.Ready,
    )

    const columns = [
        {
            id: 'preparing',
            title: t('hall.columns.preparing'),
            description: t('hall.columns.preparingDescription'),
            orders: preparingOrders,
            icon: CookingPot,
            color: 'text-orange-500',
            background: 'bg-orange-500/10',
            border: 'border-orange-500/30',
        },
        {
            id: 'ready',
            title: t('hall.columns.ready'),
            description: t('hall.columns.readyDescription'),
            orders: readyOrders,
            icon: CheckCircle,
            color: 'text-green-500',
            background: 'bg-green-500/10',
            border: 'border-green-500/30',
        },
    ]

    return (
        <div className="min-h-screen w-full bg-background p-4 md:p-6 lg:p-8">
            {/* No connection badge here: customers see this screen. It keeps refreshing every 30 s. */}
            <SoundUnlockBanner isSoundEnabled={isSoundEnabled} />
            <div className="mx-auto w-full">

                {/* Header */}
                <header className="mb-8 flex flex-wrap items-center justify-between gap-4">
                    <div className="flex items-center gap-4">
                        <div className="flex h-14 w-14 items-center justify-center rounded-2xl bg-primary text-primary-foreground">
                            <Utensils size={28} />
                        </div>

                        <div>
                            <h1 className="text-2xl font-extrabold tracking-tight md:text-3xl">
                                {t('hall.title')}
                            </h1>

                            <p className="mt-1 text-sm text-muted-foreground md:text-base">
                                {t('hall.subtitle')}
                            </p>
                        </div>
                    </div>

                    <div className="flex flex-wrap items-center gap-2">

                        {/* Clock */}
                        {settings?.isClockEnabled && (
                            <div className="flex items-center gap-2 rounded-xl border border-border bg-card px-3 py-3 text-sm font-medium">
                                <Clock3
                                    size={18}
                                    className="text-muted-foreground"
                                />

                                <time className="tabular-nums">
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

                        {/* Weather */}
                        {settings?.isWeatherEnabled && settings.weatherLocation && (
                            <WeatherWidget location={settings.weatherLocation} />
                        )}

                        {/* Sound Toggle */}
                        <button
                            type="button"
                            onClick={() => void handleToggleSound()}
                            className={`flex items-center gap-2 rounded-xl border px-4 py-3 text-sm font-semibold transition-colors ${
    isSoundEnabled
        ? 'border-green-500/30 bg-green-500/10 text-green-600'
        : 'border-border bg-card hover:bg-muted'
}`}
                        >
                            {isSoundEnabled ? (
                                <Volume2 size={19} />
                            ) : (
                                <VolumeX size={19} />
                            )}

                            <span className="hidden sm:inline">
                                {isSoundEnabled
                                    ? t('hall.disableSound')
                                    : t('hall.enableSound')}
                            </span>
                        </button>

                        {/* Refresh */}
                        <button
                            type="button"
                            onClick={() => void loadOrders()}
                            disabled={isRefreshing}
                            className="flex items-center gap-2 rounded-xl border border-border bg-card px-4 py-3 text-sm font-semibold transition-colors hover:bg-muted disabled:cursor-not-allowed disabled:opacity-50"
                        >
                            <RefreshCw
                                size={19}
                                className={isRefreshing ? 'animate-spin' : ''}
                            />

                            <span className="hidden sm:inline">
                                {t('common.refresh')}
                            </span>
                        </button>

                        {/* Theme Toggle */}
                        <button
                            type="button"
                            onClick={toggleTheme}
                            title={theme === 'dark' ? 'Light mode' : 'Dark mode'}
                            className="rounded-xl border border-border bg-card p-3 transition-colors hover:bg-muted"
                        >
                            {theme === 'dark' ? (
                                <Sun size={19} />
                            ) : (
                                <Moon size={19} />
                            )}
                        </button>
                    </div>
                </header>

                {/* Error */}
                {error && (
                    <div className="mb-6 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-destructive/30 bg-destructive/10 p-4 text-destructive">
                        <p>{error}</p>

                        <button
                            type="button"
                            onClick={() => void loadOrders(true)}
                            className="font-semibold underline"
                        >
                            {t('common.refresh')}
                        </button>
                    </div>
                )}

                {/* Loading */}
                {isLoading ? (
                    <div className="flex min-h-[400px] items-center justify-center">
                        <div className="flex flex-col items-center gap-3 text-muted-foreground">
                            <RefreshCw size={32} className="animate-spin" />
                            <p>{t('hall.loading')}</p>
                        </div>
                    </div>
                ) : (
                    <>
                        {/* Summary */}
                        <div className="mb-6 grid grid-cols-2 gap-4">
                            {columns.map((column) => {
                                const Icon = column.icon

                                return (
                                    <div
                                        key={column.id}
                                        className={`rounded-xl border ${column.border} ${column.background} p-4 md:p-5`}
                                    >
                                        <div className="flex items-center gap-2">
                                            <Icon
                                                size={21}
                                                className={column.color}
                                            />

                                            <span className="text-sm font-semibold md:text-base">
                                                {column.title}
                                            </span>
                                        </div>

                                        <p className="mt-2 text-3xl font-extrabold md:text-4xl">
                                            {column.orders.length}
                                        </p>
                                    </div>
                                )
                            })}
                        </div>

                        {/* Two-column Kanban */}
                        <div className="grid w-full grid-cols-1 items-start gap-5 lg:grid-cols-2">
                            {columns.map((column) => {
                                const Icon = column.icon

                                return (
                                    <section
                                        key={column.id}
                                        className="min-w-0 overflow-hidden rounded-2xl border border-border bg-muted/30"
                                    >
                                        {/* Column Header */}
                                        <div className={`border-b ${column.border} p-4 md:p-5`}>
                                            <div className="flex items-center justify-between gap-3">
                                                <div className="flex items-center gap-3">
                                                    <div className={`flex h-12 w-12 items-center justify-center rounded-xl ${column.background}`}>
                                                        <Icon
                                                            size={25}
                                                            className={column.color}
                                                        />
                                                    </div>

                                                    <div>
                                                        <h2 className="font-bold md:text-lg">
                                                            {column.title}
                                                        </h2>

                                                        <p className="text-xs text-muted-foreground md:text-sm">
                                                            {column.description}
                                                        </p>
                                                    </div>
                                                </div>

                                                <span className={`flex h-10 min-w-10 items-center justify-center rounded-full px-3 font-bold ${column.background} ${column.color}`}>
                                                    {column.orders.length}
                                                </span>
                                            </div>
                                        </div>

                                        {/* Orders */}
                                        <div className="flex min-h-[400px] flex-col gap-3 p-3 md:p-5">
                                            {column.orders.length === 0 ? (
                                                <div className="flex flex-1 flex-col items-center justify-center py-12 text-center">
                                                    <Icon
                                                        size={40}
                                                        className="mb-3 text-muted-foreground/40"
                                                    />

                                                    <p className="text-sm font-medium text-muted-foreground">
                                                        {t('hall.emptyColumn')}
                                                    </p>
                                                </div>
                                            ) : (
                                                column.orders.map((order) => (
                                                    <HallOrderCard
                                                        key={order.dailyOrderNumber}
                                                        order={order}
                                                    />
                                                ))
                                            )}
                                        </div>
                                    </section>
                                )
                            })}
                        </div>
                    </>
                )}
            </div>
        </div>
    )
}