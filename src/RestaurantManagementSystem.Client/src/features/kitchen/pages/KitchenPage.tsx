
import { useCallback, useEffect, useRef, useState } from 'react'
import {
    ChefHat,
    Clock,
    CheckCircle,
    RefreshCw,
    Volume2,
    VolumeX,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'

import orderApi from '../../../services/api/orderApi'

import {
    startRestaurantHub,
    onKitchenOrderPaid,
    onKitchenOrderStatusChanged,
    onRestaurantHubReconnected,
} from '../../../services/signalr/restaurantHub'

import {
    enableNotificationSound,
    playNotificationSound,
    getNotificationSoundPreference,
    saveNotificationSoundPreference,
} from '../../../services/notifications/notificationSound'

import type { KitchenOrderResponse } from '../types/kitchen.types'
import KitchenOrderCard from '../components/KitchenOrderCard'
import { getApiErrorMessage } from '../../../utils/apiError'
import { useLoadEffect } from '../../../hooks/useLoadEffect'
import LiveStatusBadge from '../../../components/status/LiveStatusBadge'
import SoundUnlockBanner from '../../../components/status/SoundUnlockBanner'
import { formatQuantity } from '../../../utils/units'
import type { KitchenProductionResponse } from '../types/kitchen.types'

const FALLBACK_REFRESH_MS = 30000

function KitchenPage() {
    const { t } = useTranslation()

    const [orders, setOrders] = useState<KitchenOrderResponse[]>([])
    const [isLoading, setIsLoading] = useState(true)
    const [hasLoaded, setHasLoaded] = useState(false)
    const [production, setProduction] = useState<KitchenProductionResponse[]>([])
    const [isRefreshing, setIsRefreshing] = useState(false)
    const [isSoundEnabled, setIsSoundEnabled] = useState(
        getNotificationSoundPreference,
    )

    const [processingOrderId, setProcessingOrderId] = useState<string | null>(null)

    const [error, setError] = useState('')
    const [actionError, setActionError] = useState('')
    const [successMessage, setSuccessMessage] = useState('')

    // Several refreshes can overlap (events, reconnect, polling); only the newest may win.
    const latestRequestRef = useRef(0)

    const loadOrders = useCallback(async (showLoading = true) => {
        const requestId = ++latestRequestRef.current

        if (showLoading) {
            setIsLoading(true)
        }

        try {
            const [data, totals] = await Promise.all([
                orderApi.getActiveKitchenOrders(),
                // Totals are a helper: if they fail, the orders still show.
                orderApi.getKitchenProduction().catch(() => null),
            ])

            if (requestId === latestRequestRef.current) {
                setOrders(data)
                if (totals) setProduction(totals)
                setHasLoaded(true)
                setError('')
            }
        } catch (loadError) {
            if (requestId === latestRequestRef.current) {
                setError(getApiErrorMessage(loadError, t('kitchen.loadError')))
            }
        } finally {
            // Whichever request finishes last ends the spinner. If a background refresh (new order,
            // reconnect, poll) overtook the first load, the first load must not keep it spinning.
            if (requestId === latestRequestRef.current) {
                setIsLoading(false)
            }
        }
    }, [t])

    // Initial load
    useLoadEffect(loadOrders)

    // SignalR subscriptions
    useEffect(() => {
        let isActive = true

        const refreshOrders = () => {
            if (isActive) {
                void loadOrders(false)
            }
        }

        const unsubscribePaid = onKitchenOrderPaid(() => {
            if (!isActive) return

            if (isSoundEnabled) {
                void playNotificationSound('new-order')
            }

            refreshOrders()
        })

        const unsubscribeStatusChanged = onKitchenOrderStatusChanged(() => {
            refreshOrders()
        })

        const unsubscribeReconnected = onRestaurantHubReconnected(() => {
            refreshOrders()
        })

        void startRestaurantHub().catch((error) => {
            console.error('Could not connect to restaurant hub:', error)
        })

        // Safety net: even if live updates are down, new orders appear within 30 seconds.
        const poll = window.setInterval(refreshOrders, FALLBACK_REFRESH_MS)

        return () => {
            isActive = false
            window.clearInterval(poll)

            unsubscribePaid()
            unsubscribeStatusChanged()
            unsubscribeReconnected()
        }
    }, [loadOrders, isSoundEnabled])

    const handleRefresh = async () => {
        setIsRefreshing(true)

        try {
            await loadOrders(false)
        } finally {
            setIsRefreshing(false)
        }
    }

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
            console.error('Could not enable notification sound:', error)
        }
    }

    const handleOrderAction = async (
        orderId: string,
        action: (id: string) => Promise<unknown>,
        message: string,
    ) => {
        setProcessingOrderId(orderId)
        setActionError('')
        setSuccessMessage('')

        try {
            await action(orderId)
            setSuccessMessage(message)
            await loadOrders(false)
        } catch (error) {
            setActionError(getApiErrorMessage(error, t('kitchen.actionError')))
        } finally {
            setProcessingOrderId(null)
        }
    }

    const handleStartPreparing = (orderId: string) => {
        void handleOrderAction(
            orderId,
            orderApi.startPreparing,
            t('kitchen.preparationStarted'),
        )
    }

    const handleMarkReady = (orderId: string) => {
        void handleOrderAction(
            orderId,
            orderApi.markReady,
            t('kitchen.markedReady'),
        )
    }

    const paidOrders = orders.filter((order) => order.status === 1)
    const preparingOrders = orders.filter((order) => order.status === 2)
    const readyOrders = orders.filter((order) => order.status === 3)

    const columns = [
        {
            status: 1,
            title: t('orders.statuses.paid'),
            count: paidOrders.length,
            orders: paidOrders,
            icon: Clock,
            color: 'text-yellow-400',
            background: 'bg-yellow-500/10',
        },
        {
            status: 2,
            title: t('orders.statuses.preparing'),
            count: preparingOrders.length,
            orders: preparingOrders,
            icon: ChefHat,
            color: 'text-blue-400',
            background: 'bg-blue-500/10',
        },
        {
            status: 3,
            title: t('orders.statuses.ready'),
            count: readyOrders.length,
            orders: readyOrders,
            icon: CheckCircle,
            color: 'text-green-400',
            background: 'bg-green-500/10',
        },
    ]

    return (
        <div className="space-y-6">
            <LiveStatusBadge />
            <SoundUnlockBanner isSoundEnabled={isSoundEnabled} />
            <div className="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
                <div className="flex items-center gap-3">
                    <div className="rounded-xl bg-[#FFD60A]/10 p-3">
                        <ChefHat className="h-7 w-7 text-[#FFD60A]" />
                    </div>

                    <div>
                        <h1 className="text-2xl font-bold text-white">
                            {t('kitchen.title')}
                        </h1>

                        <p className="mt-1 text-sm text-gray-400">
                            {t('kitchen.description')}
                        </p>
                    </div>
                </div>

                <div className="flex flex-wrap items-center gap-2">
                    <button
                        type="button"
                        onClick={handleToggleSound}
                        className="inline-flex items-center justify-center gap-2 rounded-lg border border-gray-700 bg-gray-800 px-4 py-2 text-sm font-medium text-white transition hover:bg-gray-700"
                    >
                        {isSoundEnabled ? (
                            <Volume2 className="h-4 w-4 text-green-400" />
                        ) : (
                            <VolumeX className="h-4 w-4" />
                        )}

                        {isSoundEnabled
                            ? t('kitchen.disableSound')
                            : t('kitchen.enableSound')}
                    </button>

                    <button
                        type="button"
                        onClick={handleRefresh}
                        disabled={isRefreshing}
                        className="inline-flex items-center justify-center gap-2 rounded-lg border border-gray-700 bg-gray-800 px-4 py-2 text-sm font-medium text-white transition hover:bg-gray-700 disabled:cursor-not-allowed disabled:opacity-50"
                    >
                        <RefreshCw
                            className={`h-4 w-4 ${isRefreshing ? 'animate-spin' : ''}`}
                        />
                        {t('common.refresh')}
                    </button>
                </div>
            </div>

            {successMessage && (
                <div className="rounded-lg border border-green-500/30 bg-green-500/10 px-4 py-3 text-sm text-green-400">
                    {successMessage}
                </div>
            )}

            {actionError && (
                <div className="rounded-lg border border-red-500/30 bg-red-500/10 px-4 py-3 text-sm text-red-400">
                    {actionError}
                </div>
            )}

            {isLoading ? (
                <div className="flex min-h-64 items-center justify-center">
                    <RefreshCw className="h-8 w-8 animate-spin text-[#FFD60A]" />
                </div>
            ) : error && !hasLoaded ? (
                <div className="rounded-xl border border-red-500/30 bg-red-500/10 p-6 text-center">
                    <p className="text-sm text-red-400">{error}</p>

                    <button
                        type="button"
                        onClick={() => void loadOrders()}
                        className="mt-4 rounded-lg bg-[#FFD60A] px-4 py-2 text-sm font-semibold text-black transition hover:bg-yellow-400"
                    >
                        {t('common.refresh')}
                    </button>
                </div>
            ) : (
                <>
                {/* Today's totals per product, e.g. "Strips 42.5 kg" */}
                {production.length > 0 && (
                    <section className="rounded-xl border border-gray-800 bg-gray-900 p-4">
                        <h2 className="mb-3 text-sm font-semibold text-gray-300">
                            {t('kitchen.productionToday')}
                        </h2>
                        <div className="flex flex-wrap gap-2">
                            {production.map((row) => (
                                <div
                                    key={`${row.productId}-${row.unit}`}
                                    className="rounded-lg bg-gray-800 px-3 py-2 text-sm text-white"
                                >
                                    <span className="font-semibold">{row.productName}</span>{' '}
                                    <span className="text-[#FFD60A]">{formatQuantity(row.quantity, row.unit)}</span>
                                    {row.done > 0 && (
                                        <span className="ml-1 text-xs text-gray-400">
                                            ({t('kitchen.productionDone', { amount: formatQuantity(row.done, row.unit) })})
                                        </span>
                                    )}
                                </div>
                            ))}
                        </div>
                    </section>
                )}

                {/* A failed background refresh keeps the board; the poll retries in 30 s. */}
                {error && (
                    <div
                        role="status"
                        className="rounded-lg border border-red-500/30 bg-red-500/10 px-4 py-3 text-sm text-red-400"
                    >
                        {error}
                    </div>
                )}
                <div className="grid grid-cols-1 items-start gap-4 xl:grid-cols-3">
                    {columns.map((column) => {
                        const Icon = column.icon

                        return (
                            <section
                                key={column.status}
                                className="min-w-0 rounded-xl border border-gray-800 bg-gray-950/50 p-3 sm:p-4"
                            >
                                <div className="mb-4 flex items-center justify-between">
                                    <div className="flex items-center gap-2">
                                        <div className={`rounded-lg p-2 ${column.background}`}>
                                            <Icon className={`h-5 w-5 ${column.color}`} />
                                        </div>

                                        <h2 className="font-semibold text-white">
                                            {column.title}
                                        </h2>
                                    </div>

                                    <span className={`rounded-full px-3 py-1 text-sm font-bold ${column.background} ${column.color}`}>
                                        {column.count}
                                    </span>
                                </div>

                                <div className="space-y-3">
                                    {column.orders.length === 0 ? (
                                        <div className="rounded-lg border border-dashed border-gray-800 px-3 py-8 text-center">
                                            <p className="text-sm text-gray-500">
                                                {t('kitchen.empty')}
                                            </p>
                                        </div>
                                    ) : (
                                        column.orders.map((order) => (
                                            <KitchenOrderCard
                                                key={order.orderId}
                                                order={order}
                                                isProcessing={processingOrderId === order.orderId}
                                                onStartPreparing={handleStartPreparing}
                                                onMarkReady={handleMarkReady}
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
    )
}

export default KitchenPage
