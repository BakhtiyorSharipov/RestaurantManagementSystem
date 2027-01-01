
import { useCallback, useState } from 'react'
import {
    Wallet,
    TrendingUp,
    TrendingDown,
    Receipt,
    ShoppingBag,
    XCircle,
    RefreshCw,
    BarChart3,
    Percent,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'

import dashboardApi from '../../../services/api/dashboardApi'
import DashboardCharts from '../components/DashboardCharts'

import {
    DashboardPeriod,
    type DashboardSummaryDto,
    type DashboardOrderStatisticsDto,
    type DashboardBreakdownDto,
    type DashboardOrderTypeBreakdownDto,
    type DashboardSalesTrendDto,
} from '../types/dashboard.types'
import { useLoadEffect } from '../../../hooks/useLoadEffect'
import { useLatestRequest } from '../../../hooks/useLatestRequest'
import { getApiErrorMessage } from '../../../utils/apiError'

type PeriodOption = {
    value: DashboardPeriod
    label: string
}

interface SummaryCardProps {
    title: string
    value: string
    icon: React.ElementType
    iconClassName: string
}

function SummaryCard({
                         title,
                         value,
                         icon: Icon,
                         iconClassName,
                     }: SummaryCardProps) {
    return (
        <div className="rounded-2xl border border-border bg-card p-5 shadow-sm">
            <div className="flex items-start justify-between gap-3">
                <div>
                    <p className="text-sm font-medium text-muted-foreground">
                        {title}
                    </p>
                    <p className="mt-3 text-2xl font-extrabold tracking-tight md:text-3xl">
                        {value}
                    </p>
                </div>

                <div className={`flex h-11 w-11 shrink-0 items-center justify-center rounded-xl ${iconClassName}`}>
                    <Icon size={22} />
                </div>
            </div>
        </div>
    )
}

function formatCurrency(value: number): string {
    return new Intl.NumberFormat('tg-TJ', {
        style: 'currency',
        currency: 'TJS',
        maximumFractionDigits: 2,
    }).format(value)
}

export default function DashboardPage() {
    const { t } = useTranslation()

    const [period, setPeriod] = useState<DashboardPeriod>(
        DashboardPeriod.Daily,
    )

    const [summary, setSummary] = useState<DashboardSummaryDto | null>(null)
    const [statistics, setStatistics] = useState<DashboardOrderStatisticsDto | null>(null)
    const [breakdown, setBreakdown] = useState<DashboardBreakdownDto | null>(null)
    const [salesTrend, setSalesTrend] = useState<DashboardSalesTrendDto | null>(null)
    const [orderTypes, setOrderTypes] = useState<DashboardOrderTypeBreakdownDto | null>(null)

    const [isLoading, setIsLoading] = useState(true)
    const [isRefreshing, setIsRefreshing] = useState(false)
    const [error, setError] = useState<string | null>(null)

    const periods: PeriodOption[] = [
        { value: DashboardPeriod.Daily, label: t('dashboard.periods.daily') },
        { value: DashboardPeriod.Weekly, label: t('dashboard.periods.weekly') },
        { value: DashboardPeriod.Monthly, label: t('dashboard.periods.monthly') },
    ]

    // Only the newest request may update the screen.
    const beginRequest = useLatestRequest()

    const loadDashboard = useCallback(async (showLoading = false) => {
        const isCurrent = beginRequest()

        try {
            if (showLoading) {
                setIsLoading(true)
            } else {
                setIsRefreshing(true)
            }

            setError(null)

            const params = { period }

            const [
                summaryResponse,
                statisticsResponse,
                breakdownResponse,
                salesTrendResponse,
                orderTypesResponse,
            ] = await Promise.all([
                dashboardApi.getSummary(params),
                dashboardApi.getOrderStatistics(params),
                dashboardApi.getBreakdown(params),
                dashboardApi.getSalesTrend(params),
                dashboardApi.getOrderTypeBreakdown(params),
            ])

            // A newer request (other period or dates) owns the screen now.
            if (!isCurrent()) return

            setSummary(summaryResponse)
            setStatistics(statisticsResponse)
            setBreakdown(breakdownResponse)
            setSalesTrend(salesTrendResponse)
            setOrderTypes(orderTypesResponse)
        } catch (err) {
            if (!isCurrent()) return

            console.error('Failed to load dashboard:', err)
            setError(getApiErrorMessage(err, t('dashboard.errors.loadFailed')))
        } finally {
            if (isCurrent()) {
                setIsLoading(false)
                setIsRefreshing(false)
            }
        }
    }, [period, t, beginRequest])

    useLoadEffect(useCallback(() => loadDashboard(true), [loadDashboard]))

    const formatNumber = (value: number) =>
        new Intl.NumberFormat('tg-TJ').format(value)

    const summaryCards = [
        {
            title: t('dashboard.cards.revenue'),
            value: formatCurrency(summary?.totalRevenue ?? 0),
            icon: Wallet,
            iconClassName: 'bg-blue-500/10 text-blue-500',
        },
        {
            title: t('dashboard.cards.cogs'),
            value: formatCurrency(summary?.costOfGoodsSold ?? 0),
            icon: ShoppingBag,
            iconClassName: 'bg-orange-500/10 text-orange-500',
        },
        {
            title: t('dashboard.cards.expenses'),
            value: formatCurrency(summary?.totalExpenses ?? 0),
            icon: Receipt,
            iconClassName: 'bg-red-500/10 text-red-500',
        },
        {
            title: t('dashboard.cards.netProfit'),
            value: formatCurrency(summary?.netProfit ?? 0),
            icon: summary && summary.netProfit >= 0 ? TrendingUp : TrendingDown,
            iconClassName: summary && summary.netProfit >= 0
                ? 'bg-green-500/10 text-green-500'
                : 'bg-red-500/10 text-red-500',
        },
        {
            title: t('dashboard.cards.completedOrders'),
            value: formatNumber(summary?.completedOrdersCount ?? 0),
            icon: ShoppingBag,
            iconClassName: 'bg-green-500/10 text-green-500',
        },
        {
            title: t('dashboard.cards.cancelledOrders'),
            value: formatNumber(summary?.cancelledOrdersCount ?? 0),
            icon: XCircle,
            iconClassName: 'bg-red-500/10 text-red-500',
        },
        {
            title: t('dashboard.cards.averageOrderValue'),
            value: formatCurrency(statistics?.averageOrderValue ?? 0),
            icon: BarChart3,
            iconClassName: 'bg-purple-500/10 text-purple-500',
        },
        {
            title: t('dashboard.cards.completionRate'),
            value: `${(statistics?.completionRate ?? 0).toFixed(1)}%`,
            icon: Percent,
            iconClassName: 'bg-yellow-500/10 text-yellow-600',
        },
    ]

    return (
        <div className="min-h-screen bg-background p-4 md:p-6 lg:p-8">
            <div className="mx-auto max-w-[1800px]">
                <header className="mb-8 flex flex-wrap items-center justify-between gap-4">
                    <div>
                        <h1 className="text-2xl font-extrabold tracking-tight md:text-3xl">
                            {t('dashboard.title')}
                        </h1>
                        <p className="mt-1 text-sm text-muted-foreground">
                            {t('dashboard.subtitle')}
                        </p>
                    </div>

                    <button
                        type="button"
                        onClick={() => void loadDashboard()}
                        disabled={isRefreshing || isLoading}
                        className="flex items-center gap-2 rounded-xl border border-border bg-card px-4 py-3 text-sm font-semibold transition-colors hover:bg-muted disabled:cursor-not-allowed disabled:opacity-50"
                    >
                        <RefreshCw
                            size={18}
                            className={isRefreshing ? 'animate-spin' : ''}
                        />
                        {t('common.refresh')}
                    </button>
                </header>

                <div className="mb-6 flex flex-wrap items-center justify-between gap-4">
                    <div>
                        <h2 className="font-bold">{t('dashboard.overview')}</h2>

                        {summary && (
                            <p className="mt-1 text-xs text-muted-foreground">
                                {new Date(summary.periodStart).toLocaleDateString()} -{' '}
                                {new Date(summary.periodEnd).toLocaleDateString()}
                            </p>
                        )}
                    </div>

                    <div className="flex rounded-xl border border-border bg-card p-1">
                        {periods.map((option) => (
                            <button
                                key={option.value}
                                type="button"
                                onClick={() => setPeriod(option.value)}
                                className={`rounded-lg px-4 py-2 text-sm font-semibold transition-colors ${
                                    period === option.value
                                        ? 'bg-primary text-primary-foreground'
                                        : 'text-muted-foreground hover:bg-muted'
                                }`}
                            >
                                {option.label}
                            </button>
                        ))}
                    </div>
                </div>

                {error && (
                    <div className="mb-6 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-destructive/30 bg-destructive/10 p-4 text-destructive">
                        <p>{error}</p>
                        <button
                            type="button"
                            onClick={() => void loadDashboard(true)}
                            className="font-semibold underline"
                        >
                            {t('common.refresh')}
                        </button>
                    </div>
                )}

                {isLoading ? (
                    <div className="flex min-h-[400px] items-center justify-center">
                        <div className="flex flex-col items-center gap-3 text-muted-foreground">
                            <RefreshCw size={32} className="animate-spin" />
                            <p>{t('dashboard.loading')}</p>
                        </div>
                    </div>
                ) : (
                    <>
                        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
                            {summaryCards.map((card) => (
                                <SummaryCard
                                    key={card.title}
                                    title={card.title}
                                    value={card.value}
                                    icon={card.icon}
                                    iconClassName={card.iconClassName}
                                />
                            ))}
                        </div>

                        <DashboardCharts
                            salesTrend={salesTrend}
                            breakdown={breakdown}
                            orderTypes={orderTypes}
                            period={period}
                        />
                    </>
                )}
            </div>
        </div>
    )
}
