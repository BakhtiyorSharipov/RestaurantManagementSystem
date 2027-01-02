
import { CheckCircle, ChefHat, Clock } from 'lucide-react'
import { useTranslation } from 'react-i18next'

import type { KitchenOrderResponse } from '../types/kitchen.types'
import { formatQuantity } from '../../../utils/units'

interface KitchenOrderCardProps {
    order: KitchenOrderResponse
    isProcessing: boolean
    onStartPreparing: (orderId: string) => void
    onMarkReady: (orderId: string) => void
}

function formatTime(date: string) {
    return new Date(date).toLocaleTimeString([], {
        hour: '2-digit',
        minute: '2-digit',
    })
}

function KitchenOrderCard({
                              order,
                              isProcessing,
                              onStartPreparing,
                              onMarkReady,
                          }: KitchenOrderCardProps) {
    const { t } = useTranslation()

    const isPaid = order.status === 1
    const isPreparing = order.status === 2
    const isReady = order.status === 3

    const orderTypeLabels: Record<number, string> = {
        0: t('cashier.dineIn'),
        1: t('cashier.takeaway'),
        2: t('cashier.delivery'),
    }

    const statusLabel = isPaid
        ? t('orders.statuses.paid')
        : isPreparing
            ? t('orders.statuses.preparing')
            : t('orders.statuses.ready')

    const statusColor = isPaid
        ? 'bg-yellow-500/10 text-yellow-400'
        : isPreparing
            ? 'bg-blue-500/10 text-blue-400'
            : 'bg-green-500/10 text-green-400'

    return (
        <div className="rounded-xl border border-gray-800 bg-gray-900 p-4">
            <div className="flex items-start justify-between gap-3">
                <div>
                    <h3 className="text-lg font-bold text-white">
                        #{order.dailyOrderNumber}
                    </h3>

                    <p className="mt-1 text-sm text-gray-400">
                        {orderTypeLabels[order.orderType] ?? t('common.unknown')}
                        {order.tableNumber && (
                            <span className="ml-2 rounded bg-gray-800 px-2 py-0.5 font-semibold text-white">
                                {t('cashier.table')} {order.tableNumber}
                            </span>
                        )}
                    </p>
                </div>

                <span
                    className={`rounded-full px-3 py-1 text-xs font-semibold ${statusColor}`}
                >
                    {statusLabel}
                </span>
            </div>

            <div className="mt-4 flex items-center gap-2 text-sm text-gray-400">
                <Clock className="h-4 w-4" />
                {formatTime(order.paidAtUtc ?? order.createdAtUtc)}
            </div>

            <div className="my-4 border-t border-gray-800" />

            <div className="space-y-4">
                {order.items.map((item, index) => (
                    <div
                        key={`${item.productName}-${index}`}
                        className="space-y-2"
                    >
                        <div className="flex items-center justify-between gap-3">
                            <span className="text-sm font-semibold text-gray-200">
                                {item.productName}
                            </span>

                            <span className="rounded-md bg-gray-800 px-2 py-1 text-sm font-semibold text-white">
                                {item.unit ? formatQuantity(item.quantity, item.unit) : `× ${item.quantity}`}
                            </span>
                        </div>

                        {(item.components?.length ?? 0) > 0 && (
                            <div className="ml-2 space-y-1 border-l-2 border-amber-500/60 pl-3">
                                {item.components!.map((part, partIndex) => (
                                    <div
                                        key={`${part.productName}-${partIndex}`}
                                        className="flex items-center justify-between gap-2 text-sm text-gray-200"
                                    >
                                        <span>{part.productName}</span>
                                        <span className="font-semibold text-white">
                                            {part.unit ? formatQuantity(part.quantity, part.unit) : `× ${part.quantity}`}
                                        </span>
                                    </div>
                                ))}
                            </div>
                        )}

                        {item.options?.length > 0 && (
                            <div className="ml-2 space-y-1 border-l-2 border-gray-700 pl-3">
                                {item.options.map((option, optionIndex) => {
                                    const isExtra = option.type === 2

                                    return (
                                        <div
                                            key={`${option.optionName}-${optionIndex}`}
                                            className={`flex items-center gap-2 text-sm ${
                                                isExtra
                                                    ? 'text-green-400'
                                                    : 'text-red-400'
                                            }`}
                                        >
                                            <span className="font-bold">
                                                {isExtra ? '+' : '−'}
                                            </span>

                                            <span>{option.optionName}</span>
                                        </div>
                                    )
                                })}
                            </div>
                        )}

                        {item.note && (
                            <p className="ml-2 rounded-md bg-amber-500/15 px-3 py-1.5 text-sm font-semibold text-amber-300">
                                “{item.note}”
                            </p>
                        )}
                    </div>
                ))}
            </div>

            <div className="mt-5">
                {isPaid && (
                    <button
                        type="button"
                        onClick={() => onStartPreparing(order.orderId)}
                        disabled={isProcessing}
                        className="flex w-full items-center justify-center gap-2 rounded-lg bg-[#FFD60A] px-4 py-3 text-sm font-bold text-black transition hover:bg-yellow-400 disabled:cursor-not-allowed disabled:opacity-50"
                    >
                        <ChefHat className="h-4 w-4" />
                        {isProcessing
                            ? t('common.loading')
                            : t('kitchen.startPreparing')}
                    </button>
                )}

                {isPreparing && (
                    <button
                        type="button"
                        onClick={() => onMarkReady(order.orderId)}
                        disabled={isProcessing}
                        className="flex w-full items-center justify-center gap-2 rounded-lg bg-green-600 px-4 py-3 text-sm font-bold text-white transition hover:bg-green-500 disabled:cursor-not-allowed disabled:opacity-50"
                    >
                        <CheckCircle className="h-4 w-4" />
                        {isProcessing
                            ? t('common.loading')
                            : t('kitchen.markReady')}
                    </button>
                )}

                {isReady && (
                    <div className="flex items-center justify-center gap-2 rounded-lg bg-green-500/10 px-4 py-3 text-sm font-semibold text-green-400">
                        <CheckCircle className="h-4 w-4" />
                        {t('orders.statuses.ready')}
                    </div>
                )}
            </div>
        </div>
    )
}

export default KitchenOrderCard
