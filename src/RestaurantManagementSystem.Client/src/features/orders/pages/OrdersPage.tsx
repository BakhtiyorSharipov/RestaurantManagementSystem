
import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { RefreshCw, Search } from 'lucide-react'
import { useNavigate } from 'react-router-dom'

import orderApi from '../../../services/api/orderApi'

import type {
    GetOrdersParams,
    OrderListItemResponse,
} from '../types/order.types'

import type { PaginationResponse } from '../../../types/pagination.types'

const PAGE_SIZE = 10

function formatDate(date: string, locale: string) {
    return new Date(date).toLocaleString(locale)
}

function formatCurrency(amount: number) {
    return new Intl.NumberFormat('tg-TJ', {
        style: 'currency',
        currency: 'TJS',
    }).format(amount)
}

function OrdersPage() {
    const { t, i18n } = useTranslation()
    const navigate = useNavigate()

    const [orders, setOrders] = useState<OrderListItemResponse[]>([])
    const [pagination, setPagination] =
        useState<PaginationResponse<OrderListItemResponse> | null>(null)

    const [page, setPage] = useState(1)
    const [status, setStatus] = useState('')
    const [search, setSearch] = useState('')
    const [appliedSearch, setAppliedSearch] = useState('')

    const [isLoading, setIsLoading] = useState(true)
    const [error, setError] = useState<string | null>(null)
    const [reloadKey, setReloadKey] = useState(0)

    const getStatusLabel = (value: number) => {
        const statusKeys: Record<number, string> = {
            0: 'pendingPayment',
            1: 'paid',
            2: 'preparing',
            3: 'ready',
            4: 'completed',
            5: 'cancelled',
        }

        const key = statusKeys[value]

        return key
            ? t(`orders.statuses.${key}`)
            : t('common.unknown')
    }

    const getOrderTypeLabel = (value: number) => {
        switch (value) {
            case 0:
                return t('cashier.dineIn')
            case 1:
                return t('cashier.takeaway')
            case 2:
                return t('cashier.delivery')
            default:
                return t('common.unknown')
        }
    }

    const dateLocale = {
        tg: 'tg-TJ',
        ru: 'ru-RU',
        en: 'en-US',
    }[i18n.language] ?? 'tg-TJ'

    useEffect(() => {
        let isActive = true

        const loadOrders = async () => {
            try {
                setIsLoading(true)
                setError(null)

                const params: GetOrdersParams = {
                    page,
                    pageSize: PAGE_SIZE,
                    ...(status !== '' && { status: Number(status) }),
                    ...(appliedSearch !== '' && { search: appliedSearch }),
                }

                const response = await orderApi.getOrders(params)

                if (isActive) {
                    setOrders(response.items)
                    setPagination(response)
                }
            } catch {
                if (isActive) {
                    setError(t('orders.loadError'))
                }
            } finally {
                if (isActive) {
                    setIsLoading(false)
                }
            }
        }

        void loadOrders()

        return () => {
            isActive = false
        }
    }, [page, status, appliedSearch, reloadKey, t])

    const handleSearch = () => {
        setPage(1)
        setAppliedSearch(search.trim())
    }

    const handleStatusChange = (value: string) => {
        setPage(1)
        setStatus(value)
    }

    const handleRefresh = () => {
        setReloadKey((current) => current + 1)
    }

    const handleOrderClick = (orderId: string) => {
        navigate(`/orders/${orderId}`)
    }

    return (
        <div className="min-h-screen bg-[var(--color-background)] p-6">
            <div className="mx-auto max-w-7xl space-y-6">

                {/* Header */}
                <div className="flex flex-wrap items-center justify-between gap-4">
                    <div>
                        <h1 className="text-2xl font-bold">
                            {t('orders.title')}
                        </h1>

                        <p className="mt-1 text-sm text-[var(--color-text-secondary)]">
                            {t('orders.description')}
                        </p>
                    </div>

                    <button
                        type="button"
                        onClick={handleRefresh}
                        disabled={isLoading}
                        className="flex items-center gap-2 rounded-lg bg-brand-yellow px-4 py-2 font-semibold text-black disabled:opacity-50"
                    >
                        <RefreshCw size={16} />
                        {t('common.refresh')}
                    </button>
                </div>

                {/* Filters */}
                <div className="flex flex-wrap gap-3">
                    <div className="relative min-w-[220px] flex-1">
                        <Search
                            size={18}
                            className="absolute left-3 top-1/2 -translate-y-1/2 text-[var(--color-text-secondary)]"
                        />

                        <input
                            value={search}
                            onChange={(event) => setSearch(event.target.value)}
                            onKeyDown={(event) => {
                                if (event.key === 'Enter') {
                                    handleSearch()
                                }
                            }}
                            placeholder={t('orders.searchPlaceholder')}
                            className="w-full rounded-lg border border-[var(--color-surface-light)] bg-[var(--color-surface)] py-2 pl-10 pr-3 outline-none"
                        />
                    </div>

                    <button
                        type="button"
                        onClick={handleSearch}
                        disabled={isLoading}
                        className="rounded-lg bg-brand-yellow px-5 py-2 font-semibold text-black disabled:opacity-50"
                    >
                        {t('common.search')}
                    </button>

                    <select
                        value={status}
                        onChange={(event) => handleStatusChange(event.target.value)}
                        className="rounded-lg border border-[var(--color-surface-light)] bg-[var(--color-surface)] px-4 py-2"
                    >
                        <option value="">
                            {t('orders.allStatuses')}
                        </option>
                        <option value="0">{getStatusLabel(0)}</option>
                        <option value="1">{getStatusLabel(1)}</option>
                        <option value="2">{getStatusLabel(2)}</option>
                        <option value="3">{getStatusLabel(3)}</option>
                        <option value="4">{getStatusLabel(4)}</option>
                        <option value="5">{getStatusLabel(5)}</option>
                    </select>
                </div>

                {/* Error */}
                {error && (
                    <div className="rounded-lg bg-red-500/10 p-4 text-red-500">
                        {error}
                    </div>
                )}

                {/* Orders Table */}
                <div className="overflow-x-auto rounded-xl border border-[var(--color-surface-light)] bg-[var(--color-surface)]">
                    <table className="w-full text-left text-sm">
                        <thead className="border-b border-[var(--color-surface-light)] text-[var(--color-text-secondary)]">
                        <tr>
                            <th className="p-4">{t('orders.order')}</th>
                            <th className="p-4">{t('orders.type')}</th>
                            <th className="p-4">{t('orders.customer')}</th>
                            <th className="p-4">{t('orders.status')}</th>
                            <th className="p-4">{t('orders.total')}</th>
                            <th className="p-4">{t('orders.created')}</th>
                        </tr>
                        </thead>

                        <tbody>
                        {isLoading ? (
                            <tr>
                                <td colSpan={6} className="p-8 text-center">
                                    {t('orders.loading')}
                                </td>
                            </tr>
                        ) : orders.length === 0 ? (
                            <tr>
                                <td
                                    colSpan={6}
                                    className="p-8 text-center text-[var(--color-text-secondary)]"
                                >
                                    {t('orders.empty')}
                                </td>
                            </tr>
                        ) : (
                            orders.map((order) => (
                                <tr
                                    key={order.id}
                                    onClick={() => handleOrderClick(order.id)}
                                    className="cursor-pointer border-b border-[var(--color-surface-light)] last:border-0 hover:bg-[var(--color-surface-light)]"
                                >
                                    <td className="p-4 font-semibold">
                                        #{order.dailyOrderNumber}
                                    </td>

                                    <td className="p-4">
                                        {getOrderTypeLabel(order.orderType)}
                                    </td>

                                    <td className="p-4">
                                        {order.customerName ||
                                            order.customerPhone ||
                                            t('orders.walkIn')}
                                    </td>

                                    <td className="p-4">
                                        {getStatusLabel(order.status)}
                                    </td>

                                    <td className="p-4 font-semibold">
                                        {formatCurrency(order.totalAmount)}
                                    </td>

                                    <td className="p-4 text-[var(--color-text-secondary)]">
                                        {formatDate(order.createdAtUtc, dateLocale)}
                                    </td>
                                </tr>
                            ))
                        )}
                        </tbody>
                    </table>
                </div>

                {/* Pagination */}
                <div className="flex flex-wrap items-center justify-between gap-3">
                    <p className="text-sm text-[var(--color-text-secondary)]">
                        {t('orders.totalOrders')}: {pagination?.totalCount ?? 0}
                    </p>

                    <div className="flex items-center gap-3">
                        <button
                            type="button"
                            disabled={!pagination?.hasPreviousPage || isLoading}
                            onClick={() => setPage((current) => current - 1)}
                            className="rounded-lg border border-[var(--color-surface-light)] px-4 py-2 disabled:opacity-40"
                        >
                            {t('common.previous')}
                        </button>

                        <span className="text-sm">
                            {t('orders.page', {
                                current: pagination?.page ?? 1,
                                total: pagination?.totalPages ?? 1,
                            })}
                        </span>

                        <button
                            type="button"
                            disabled={!pagination?.hasNextPage || isLoading}
                            onClick={() => setPage((current) => current + 1)}
                            className="rounded-lg border border-[var(--color-surface-light)] px-4 py-2 disabled:opacity-40"
                        >
                            {t('common.next')}
                        </button>
                    </div>
                </div>

            </div>
        </div>
    )
}

export default OrdersPage
