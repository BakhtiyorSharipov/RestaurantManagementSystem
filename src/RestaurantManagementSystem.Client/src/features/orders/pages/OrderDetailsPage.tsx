
import { useCallback, useState } from 'react'
import {
    ArrowLeft,
    RefreshCw,
    ChefHat,
    CheckCircle,
    XCircle,
    Printer,
    FileText,
} from 'lucide-react'
import { useNavigate, useParams } from 'react-router-dom'
import { useTranslation } from 'react-i18next'

import orderApi from '../../../services/api/orderApi'
import { useAuth } from '../../../app/providers/AuthProvider'
import { useRestaurantSettings } from '../../../app/providers/RestaurantSettingsProvider'

import OrderReceipt from '../components/OrderReceipt'
import DeliveryNote from '../components/DeliveryNote'
import { printA4 } from '../../../utils/printA4'

import { PaymentMethodValue } from '../types/order.types'
import type { GetOrderByIdResponse, PaymentMethod } from '../types/order.types'
import { getApiErrorMessage } from '../../../utils/apiError'
import { useLoadEffect } from '../../../hooks/useLoadEffect'
import { formatComboPart, formatQuantity } from '../../../utils/units'

function formatCurrency(amount: number) {
    return new Intl.NumberFormat('tg-TJ', {
        style: 'currency',
        currency: 'TJS',
    }).format(amount)
}

function formatDate(date: string, language: string) {
    const localeMap: Record<string, string> = {
        tg: 'tg-TJ',
        ru: 'ru-RU',
        en: 'en-US',
    }

    const locale = localeMap[language.split('-')[0]] ?? 'tg-TJ'

    return new Date(date).toLocaleString(locale)
}

function OrderDetailsPage() {
    const { orderId } = useParams<{ orderId: string }>()
    const navigate = useNavigate()
    const { employee } = useAuth()
    const { t, i18n } = useTranslation()
    const { settings } = useRestaurantSettings()

    const [order, setOrder] = useState<GetOrderByIdResponse | null>(null)
    const [isLoading, setIsLoading] = useState(true)
    const [isProcessing, setIsProcessing] = useState(false)
    const [error, setError] = useState<string | null>(null)
    const [actionMessage, setActionMessage] = useState<string | null>(null)
    const [cancellationReason, setCancellationReason] = useState('')

    const role = employee?.role

    const isAdmin = role === 'SystemAdmin' || role === 'Admin'
    const isCashier = role === 'Cashier'
    const isCook = role === 'Cook'

    const canStartPreparing = isAdmin || isCook
    const canMarkReady = isAdmin || isCook
    const canComplete = isAdmin || isCashier
    const canCancel = isAdmin || isCashier

    const loadOrder = useCallback(async () => {
        if (!orderId) {
            setError(t('orderDetails.missingOrderId'))
            setIsLoading(false)
            return
        }

        try {
            // The full-page "Loading…" is only for the first load; refreshing after an action
            // keeps the order on screen.
            setError(null)

            const response = await orderApi.getOrderById(orderId)
            setOrder(response)
        } catch (loadError) {
            setError(getApiErrorMessage(loadError, t('orderDetails.loadError')))
        } finally {
            setIsLoading(false)
        }
    }, [orderId, t])

    useLoadEffect(loadOrder)

    const executeAction = async (
        action: () => Promise<unknown>,
        successMessage: string,
    ): Promise<boolean> => {
        if (!orderId || isProcessing) return false

        try {
            setIsProcessing(true)
            setError(null)
            setActionMessage(null)

            await action()

            setActionMessage(successMessage)
            await loadOrder()
            return true
        } catch (actionError) {
            setError(getApiErrorMessage(actionError, t('orderDetails.actionError')))
            // Show the order's real state (for example, someone else already changed it).
            await loadOrder()
            return false
        } finally {
            setIsProcessing(false)
        }
    }

    // An order still awaiting payment (for example, the till was reloaded after "Create order")
    // can be paid here.
    const handlePay = async (method: PaymentMethod) => {
        if (!window.confirm(t('orderDetails.payConfirmation', {
            orderNumber: order?.dailyOrderNumber,
        }))) {
            return
        }

        await executeAction(
            async () => {
                if (order?.payment?.method !== PaymentMethodValue[method]) {
                    await orderApi.selectPaymentMethod(orderId!, {
                        method: PaymentMethodValue[method],
                    })
                }

                await orderApi.confirmPayment(orderId!, { transactionReference: null })
            },
            t('cashier.paymentConfirmed'),
        )
    }

    const handleStartPreparing = async () => {
        await executeAction(
            () => orderApi.startPreparing(orderId!),
            t('orderDetails.preparationStarted'),
        )
    }

    const handleMarkReady = async () => {
        await executeAction(
            () => orderApi.markReady(orderId!),
            t('orderDetails.markedReady'),
        )
    }

    const handleComplete = async () => {
        await executeAction(
            () => orderApi.complete(orderId!),
            t('orderDetails.completed'),
        )
    }

    const handleCancel = async () => {
        if (!window.confirm(t('orderDetails.cancelConfirmation'))) {
            return
        }

        const cancelled = await executeAction(
            () =>
                orderApi.cancel(orderId!, {
                    cancellationReason: cancellationReason.trim() || null,
                }),
            t('orderDetails.cancelled'),
        )

        // Keep the typed reason if the cancel failed, so it can be retried.
        if (cancelled) {
            setCancellationReason('')
        }
    }

    if (isLoading) {
        return (
            <div className="p-6 text-center">
                {t('orderDetails.loading')}
            </div>
        )
    }

    if (error && !order) {
        return (
            <div className="space-y-4 p-6">
                <p className="text-red-500">{error}</p>

                <button
                    onClick={() => navigate('/orders')}
                    className="rounded-lg bg-brand-yellow px-4 py-2 font-semibold text-black"
                >
                    {t('orderDetails.backToOrders')}
                </button>
            </div>
        )
    }

    if (!order) {
        return (
            <div className="p-6">
                {t('orderDetails.notFound')}
            </div>
        )
    }

    const orderTypeLabels: Record<number, string> = {
        0: t('cashier.dineIn'),
        1: t('cashier.takeaway'),
        2: t('cashier.delivery'),
    }

    const statusLabels: Record<number, string> = {
        0: t('orders.statuses.pendingPayment'),
        1: t('orders.statuses.paid'),
        2: t('orders.statuses.preparing'),
        3: t('orders.statuses.ready'),
        4: t('orders.statuses.completed'),
        5: t('orders.statuses.cancelled'),
    }

    const paymentMethodLabels: Record<number, string> = {
        0: t('cashier.cash'),
        1: t('cashier.nonCash'),
        2: t('cashier.payLater'),
    }

    const paymentStatusLabels: Record<number, string> = {
        0: t('cashier.paymentPending'),
        1: t('cashier.paymentSucceeded'),
        2: t('cashier.paymentFailed'),
    }

    const isTerminal = order.status === 4 || order.status === 5
    // The API requires a reason once money has been taken (any status after PendingPayment).
    const needsCancellationReason = order.status !== 0
    const cancellationReasonMissing =
        needsCancellationReason && cancellationReason.trim() === ''

    const canPrintReceipt =
        (isAdmin || isCashier) &&
        order.payment?.status === 1 &&
        order.status !== 0 &&
        order.status !== 5

    // A delivery note goes with deliveries and with orders for regular customers.
    const canPrintDeliveryNote =
        (isAdmin || isCashier) &&
        order.status !== 5 &&
        (order.orderType === 2 || !!order.customerId)

    return (
        <div className="min-h-screen bg-[var(--color-background)] p-6">
            <div className="mx-auto max-w-7xl space-y-6">

                {/* Header */}
                <div className="flex flex-wrap items-center justify-between gap-4">
                    <div className="flex items-center gap-3">
                        <button
                            onClick={() => navigate('/orders')}
                            className="rounded-lg border border-[var(--color-surface-light)] p-2"
                        >
                            <ArrowLeft size={20} />
                        </button>

                        <div>
                            <h1 className="text-2xl font-bold">
                                {t('orderDetails.orderNumber', {
                                    number: order.dailyOrderNumber,
                                })}
                            </h1>

                            <p className="text-sm text-[var(--color-text-secondary)]">
                                {t('orderDetails.createdAt', {
                                    date: formatDate(order.createdAtUtc, i18n.language),
                                })}
                            </p>
                        </div>
                    </div>

                    <div className="flex flex-wrap gap-2">
                        {canPrintReceipt && (
                            <button
                                onClick={() => window.print()}
                                className="flex items-center gap-2 rounded-lg border border-[var(--color-surface-light)] px-4 py-2 font-semibold"
                            >
                                <Printer size={16} />
                                {t('receipt.printReceipt')}
                            </button>
                        )}

                        {canPrintDeliveryNote && (
                            <button
                                onClick={printA4}
                                className="flex items-center gap-2 rounded-lg border border-[var(--color-surface-light)] px-4 py-2 font-semibold"
                            >
                                <FileText size={16} />
                                {t('deliveryNote.print')}
                            </button>
                        )}

                        <button
                            onClick={() => void loadOrder()}
                            disabled={isProcessing || isLoading}
                            className="flex items-center gap-2 rounded-lg bg-brand-yellow px-4 py-2 font-semibold text-black disabled:opacity-50"
                        >
                            <RefreshCw size={16} />
                            {t('common.refresh')}
                        </button>
                    </div>
                </div>

                {/* Action feedback */}
                {error && (
                    <div className="rounded-lg bg-red-500/10 p-4 text-sm text-red-500">
                        {error}
                    </div>
                )}

                {actionMessage && (
                    <div className="rounded-lg bg-green-500/10 p-4 text-sm text-green-600">
                        {actionMessage}
                    </div>
                )}

                {/* Order Actions */}
                {!isTerminal && (
                    <div className="rounded-xl border border-[var(--color-surface-light)] bg-[var(--color-surface)] p-5">
                        <h2 className="mb-4 text-lg font-semibold">
                            {t('orderDetails.actions')}
                        </h2>

                        <div className="flex flex-wrap gap-3">
                            {order.status === 0 && canComplete && (
                                <>
                                    <button
                                        onClick={() => void handlePay('Cash')}
                                        disabled={isProcessing}
                                        className="flex items-center gap-2 rounded-lg bg-emerald-600 px-4 py-3 font-semibold text-white disabled:opacity-50"
                                    >
                                        <CheckCircle size={18} />
                                        {t('orderDetails.payWith', { method: t('cashier.cash') })}
                                    </button>
                                    <button
                                        onClick={() => void handlePay('NonCash')}
                                        disabled={isProcessing}
                                        className="flex items-center gap-2 rounded-lg bg-sky-600 px-4 py-3 font-semibold text-white disabled:opacity-50"
                                    >
                                        <CheckCircle size={18} />
                                        {t('orderDetails.payWith', { method: t('cashier.nonCash') })}
                                    </button>
                                </>
                            )}

                            {order.status === 1 && canStartPreparing && (
                                <button
                                    onClick={() => void handleStartPreparing()}
                                    disabled={isProcessing}
                                    className="flex items-center gap-2 rounded-lg bg-blue-600 px-4 py-2 font-semibold text-white disabled:opacity-50"
                                >
                                    <ChefHat size={18} />
                                    {t('orderDetails.startPreparing')}
                                </button>
                            )}

                            {order.status === 2 && canMarkReady && (
                                <button
                                    onClick={() => void handleMarkReady()}
                                    disabled={isProcessing}
                                    className="flex items-center gap-2 rounded-lg bg-green-600 px-4 py-2 font-semibold text-white disabled:opacity-50"
                                >
                                    <CheckCircle size={18} />
                                    {t('orderDetails.markReady')}
                                </button>
                            )}

                            {order.status === 3 && canComplete && (
                                <button
                                    onClick={() => void handleComplete()}
                                    disabled={isProcessing}
                                    className="flex items-center gap-2 rounded-lg bg-brand-yellow px-4 py-2 font-semibold text-black disabled:opacity-50"
                                >
                                    <CheckCircle size={18} />
                                    {t('orderDetails.completeOrder')}
                                </button>
                            )}

                            {canCancel && (
                                <div className="w-full space-y-3 border-t border-[var(--color-surface-light)] pt-4">
                                    <label className="block text-sm font-medium">
                                        {t('orderDetails.cancellationReason')}
                                    </label>

                                    <textarea
                                        value={cancellationReason}
                                        onChange={(event) =>
                                            setCancellationReason(event.target.value)
                                        }
                                        disabled={isProcessing}
                                        rows={2}
                                        placeholder={t('orderDetails.cancellationPlaceholder')}
                                        maxLength={500}
                                        className="w-full rounded-lg border border-[var(--color-surface-light)] bg-[var(--color-background)] p-3 outline-none focus:border-brand-yellow disabled:opacity-50"
                                    />

                                    {cancellationReasonMissing && (
                                        <p className="text-sm text-[var(--color-text-secondary)]">
                                            {t('orderDetails.cancellationReasonRequired')}
                                        </p>
                                    )}

                                    <button
                                        onClick={() => void handleCancel()}
                                        disabled={isProcessing || cancellationReasonMissing}
                                        className="flex items-center gap-2 rounded-lg bg-red-600 px-4 py-2 font-semibold text-white disabled:opacity-50"
                                    >
                                        <XCircle size={18} />
                                        {t('orderDetails.cancelOrder')}
                                    </button>
                                </div>
                            )}

                            {isProcessing && (
                                <p className="w-full text-sm text-[var(--color-text-secondary)]">
                                    {t('orderDetails.processing')}
                                </p>
                            )}
                        </div>
                    </div>
                )}

                {/* Order and Payment Information */}
                <div className="grid gap-6 md:grid-cols-2">
                    <div className="rounded-xl border border-[var(--color-surface-light)] bg-[var(--color-surface)] p-5">
                        <h2 className="mb-4 text-lg font-semibold">
                            {t('orderDetails.orderInformation')}
                        </h2>

                        <div className="space-y-3 text-sm">
                            <div className="flex justify-between gap-4">
                                <span className="text-[var(--color-text-secondary)]">
                                    {t('orderDetails.orderType')}
                                </span>
                                <span>
                                    {orderTypeLabels[order.orderType] ?? t('common.unknown')}
                                    {order.tableNumber && ` · ${t('cashier.table')} ${order.tableNumber}`}
                                </span>
                            </div>

                            <div className="flex justify-between gap-4">
                                <span className="text-[var(--color-text-secondary)]">
                                    {t('orderDetails.status')}
                                </span>
                                <span>
                                    {statusLabels[order.status] ?? t('common.unknown')}
                                </span>
                            </div>

                            <div className="flex justify-between gap-4">
                                <span className="text-[var(--color-text-secondary)]">
                                    {t('orderDetails.customer')}
                                </span>
                                <span>
                                    {order.customerName || t('orders.walkIn')}
                                </span>
                            </div>

                            <div className="flex justify-between gap-4">
                                <span className="text-[var(--color-text-secondary)]">
                                    {t('orderDetails.phone')}
                                </span>
                                <span>{order.customerPhone || '-'}</span>
                            </div>

                            {order.orderType === 2 && (
                                <>
                                    <div className="flex justify-between gap-4">
                                        <span className="text-[var(--color-text-secondary)]">
                                            {t('orderDetails.address')}
                                        </span>
                                        <span>{order.deliveryAddress || '-'}</span>
                                    </div>

                                    <div className="flex justify-between gap-4">
                                        <span className="text-[var(--color-text-secondary)]">
                                            {t('orderDetails.instructions')}
                                        </span>
                                        <span>{order.deliveryInstructions || '-'}</span>
                                    </div>
                                </>
                            )}
                        </div>
                    </div>

                    <div className="rounded-xl border border-[var(--color-surface-light)] bg-[var(--color-surface)] p-5">
                        <h2 className="mb-4 text-lg font-semibold">
                            {t('orderDetails.paymentInformation')}
                        </h2>

                        {order.payment ? (
                            <div className="space-y-3 text-sm">
                                <div className="flex justify-between gap-4">
                                    <span className="text-[var(--color-text-secondary)]">
                                        {t('orderDetails.method')}
                                    </span>
                                    <span>
                                        {order.payment.method === null
                                            ? '-'
                                            : paymentMethodLabels[order.payment.method] ?? t('common.unknown')}
                                        {order.payment.provider && ` · ${order.payment.provider}`}
                                    </span>
                                </div>

                                {order.payment.amountReceived != null && (
                                    <div className="flex justify-between gap-4">
                                        <span className="text-[var(--color-text-secondary)]">
                                            {t('cashier.amountReceived')}
                                        </span>
                                        <span>
                                            {formatCurrency(order.payment.amountReceived)} · {t('cashier.change')}{' '}
                                            {formatCurrency(order.payment.changeGiven ?? 0)}
                                        </span>
                                    </div>
                                )}

                                <div className="flex justify-between gap-4">
                                    <span className="text-[var(--color-text-secondary)]">
                                        {t('orderDetails.status')}
                                    </span>
                                    <span>
                                        {paymentStatusLabels[order.payment.status] ?? t('common.unknown')}
                                    </span>
                                </div>

                                <div className="flex justify-between gap-4">
                                    <span className="text-[var(--color-text-secondary)]">
                                        {t('orderDetails.amount')}
                                    </span>
                                    <span>{formatCurrency(order.payment.amount)}</span>
                                </div>

                                <div className="flex justify-between gap-4">
                                    <span className="text-[var(--color-text-secondary)]">
                                        {t('orderDetails.transactionReference')}
                                    </span>
                                    <span>{order.payment.transactionReference || '-'}</span>
                                </div>

                                <div className="flex justify-between gap-4">
                                    <span className="text-[var(--color-text-secondary)]">
                                        {t('orderDetails.confirmedAt')}
                                    </span>
                                    <span>
                                        {order.payment.confirmedAtUtc
                                            ? formatDate(order.payment.confirmedAtUtc, i18n.language)
                                            : '-'}
                                    </span>
                                </div>
                            </div>
                        ) : (
                            <p className="text-sm text-[var(--color-text-secondary)]">
                                {t('orderDetails.noPayment')}
                            </p>
                        )}
                    </div>
                </div>

                {/* Order Items */}
                <div className="overflow-x-auto rounded-xl border border-[var(--color-surface-light)] bg-[var(--color-surface)]">
                    <div className="border-b border-[var(--color-surface-light)] p-5">
                        <h2 className="text-lg font-semibold">
                            {t('orderDetails.orderItems')}
                        </h2>
                    </div>

                    <table className="w-full text-left text-sm">
                        <thead className="border-b border-[var(--color-surface-light)] text-[var(--color-text-secondary)]">
                        <tr>
                            <th className="p-4">{t('orderDetails.product')}</th>
                            <th className="p-4">{t('orderDetails.unitPrice')}</th>
                            <th className="p-4">{t('orderDetails.quantity')}</th>
                            <th className="p-4">{t('orderDetails.kitchen')}</th>
                            <th className="p-4">{t('orderDetails.total')}</th>
                        </tr>
                        </thead>

                        <tbody>
                        {order.items.map((item, index) => (
                            <tr
                                key={`${item.productId}-${index}`}
                                className="border-b border-[var(--color-surface-light)] last:border-0"
                            >
                                <td className="p-4">
                                    <div className="font-semibold">
                                        {item.productName}
                                    </div>

                                    {(item.components?.length ?? 0) > 0 && (
                                        <div className="mt-2 space-y-1">
                                            {item.components!.map((part, partIndex) => (
                                                <div
                                                    key={`${part.productId}-${partIndex}`}
                                                    className="flex flex-wrap items-center gap-2 text-xs text-[var(--color-text-secondary)]"
                                                >
                                                    <span>
                                                        · {part.groupName ? `${part.groupName}: ` : ''}
                                                        {formatComboPart(part.productName, part.quantity, part.unit)}
                                                    </span>
                                                    {part.extraPrice > 0 && (
                                                        <span className="font-medium text-brand-yellow">
                                                            +{formatCurrency(part.extraPrice)}
                                                        </span>
                                                    )}
                                                </div>
                                            ))}
                                        </div>
                                    )}

                                    {item.note && (
                                        <div className="mt-1 text-xs italic text-amber-500">
                                            “{item.note}”
                                        </div>
                                    )}

                                    {item.options?.length > 0 && (
                                        <div className="mt-2 space-y-1">
                                            {item.options.map((option, optionIndex) => (
                                                <div
                                                    key={`${option.optionName}-${optionIndex}`}
                                                    className="flex flex-wrap items-center gap-2 text-xs text-[var(--color-text-secondary)]"
                                                >
                                                        <span>
                                                            {option.type === 1 ? '−' : '+'} {option.optionName}
                                                        </span>

                                                    {option.additionalPrice > 0 && (
                                                        <span className="font-medium text-brand-yellow">
                                                                +{formatCurrency(option.additionalPrice)}
                                                            </span>
                                                    )}
                                                </div>
                                            ))}
                                        </div>
                                    )}
                                </td>

                                <td className="p-4">
                                    {formatCurrency(item.unitPrice)}
                                </td>

                                <td className="p-4">
                                    {item.unit ? formatQuantity(item.quantity, item.unit) : item.quantity}
                                </td>

                                <td className="p-4">
                                    {item.sendToKitchen
                                        ? t('common.yes')
                                        : t('common.no')}
                                </td>

                                <td className="p-4 font-semibold">
                                    {formatCurrency(item.lineTotal)}
                                </td>
                            </tr>
                        ))}
                        </tbody>
                    </table>

                    <div className="flex justify-end p-5">
                        <div className="text-right">
                            <p className="text-sm text-[var(--color-text-secondary)]">
                                {t('orderDetails.grandTotal')}
                            </p>

                            <p className="text-2xl font-bold">
                                {formatCurrency(order.totalAmount)}
                            </p>
                        </div>
                    </div>
                </div>

                {/* Cancellation Information */}
                {order.cancellationReason && (
                    <div className="rounded-lg bg-red-500/10 p-4">
                        <p className="font-semibold text-red-500">
                            {t('orderDetails.cancellationReason')}
                        </p>

                        <p className="mt-1 text-sm">
                            {order.cancellationReason}
                        </p>
                    </div>
                )}
            </div>

            {canPrintDeliveryNote && <DeliveryNote order={order} settings={settings} />}

            {/* Print-only receipt */}
            {canPrintReceipt && (
                <OrderReceipt
                    order={order}
                    settings={settings}
                />
            )}
        </div>
    )
}

export default OrderDetailsPage
