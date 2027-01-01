
import { useCallback, useState } from 'react'
import {
    RefreshCw,
    Wallet,
    ShoppingBag,
    Receipt,
    TrendingUp,
    TrendingDown,
    CalendarDays,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'

import reportApi from '../../../services/api/reportApi'
import ReportsDetails from '../components/ReportsDetails'

import type {
    ReportDateRangeRequest,
    SalesReportDto,
    TopProductsReportDto,
    ExpensesReportDto,
    ProfitLossReportDto,
} from '../types/report.types'
import { useLoadEffect } from '../../../hooks/useLoadEffect'
import { useLatestRequest } from '../../../hooks/useLatestRequest'
import { getApiErrorMessage } from '../../../utils/apiError'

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

function getToday(): string {
    const date = new Date()

    // Use the restaurant's local business timezone.
    return new Intl.DateTimeFormat('en-CA', {
        timeZone: 'Asia/Dushanbe',
        year: 'numeric',
        month: '2-digit',
        day: '2-digit',
    }).format(date)
}

function getFirstDayOfMonth(): string {
    const today = getToday()
    return `${today.substring(0, 7)}-01`
}

export default function ReportsPage() {
    const { t } = useTranslation()

    const [fromDate, setFromDate] = useState(getFirstDayOfMonth)
    const [toDate, setToDate] = useState(getToday)

    const [sales, setSales] = useState<SalesReportDto | null>(null)
    const [topProducts, setTopProducts] = useState<TopProductsReportDto | null>(null)
    const [expenses, setExpenses] = useState<ExpensesReportDto | null>(null)
    const [profitLoss, setProfitLoss] = useState<ProfitLossReportDto | null>(null)

    const [isLoading, setIsLoading] = useState(true)
    const [isRefreshing, setIsRefreshing] = useState(false)
    const [error, setError] = useState<string | null>(null)

    // Only the newest request may update the screen.
    const beginRequest = useLatestRequest()

    const loadReports = useCallback(async (showLoading = false) => {
        if (fromDate > toDate) {
            setError(t('reports.errors.invalidDateRange'))
            return
        }

        const isCurrent = beginRequest()

        try {
            if (showLoading) {
                setIsLoading(true)
            } else {
                setIsRefreshing(true)
            }

            setError(null)

            const params: ReportDateRangeRequest = {
                fromDate,
                toDate,
            }

            const [
                salesResponse,
                topProductsResponse,
                expensesResponse,
                profitLossResponse,
            ] = await Promise.all([
                reportApi.getSales(params),
                reportApi.getTopProducts({ ...params, limit: 10 }),
                reportApi.getExpenses(params),
                reportApi.getProfitLoss(params),
            ])

            // A newer request (other period or dates) owns the screen now.
            if (!isCurrent()) return

            setSales(salesResponse)
            setTopProducts(topProductsResponse)
            setExpenses(expensesResponse)
            setProfitLoss(profitLossResponse)
        } catch (err) {
            if (!isCurrent()) return

            console.error('Failed to load reports:', err)
            setError(getApiErrorMessage(err, t('reports.errors.loadFailed')))
        } finally {
            if (isCurrent()) {
                setIsLoading(false)
                setIsRefreshing(false)
            }
        }
    }, [fromDate, toDate, t, beginRequest])

    useLoadEffect(useCallback(() => loadReports(true), [loadReports]))

    const profitIsPositive = (profitLoss?.netProfit ?? 0) >= 0

    const summaryCards = [
        {
            title: t('reports.cards.revenue'),
            value: formatCurrency(sales?.totalRevenue ?? 0),
            icon: Wallet,
            iconClassName: 'bg-blue-500/10 text-blue-500',
        },
        {
            title: t('reports.cards.cogs'),
            value: formatCurrency(profitLoss?.costOfGoodsSold ?? 0),
            icon: ShoppingBag,
            iconClassName: 'bg-orange-500/10 text-orange-500',
        },
        {
            title: t('reports.cards.expenses'),
            value: formatCurrency(expenses?.totalExpenses ?? 0),
            icon: Receipt,
            iconClassName: 'bg-red-500/10 text-red-500',
        },
        {
            title: t('reports.cards.netProfit'),
            value: formatCurrency(profitLoss?.netProfit ?? 0),
            icon: profitIsPositive ? TrendingUp : TrendingDown,
            iconClassName: profitIsPositive
                ? 'bg-green-500/10 text-green-500'
                : 'bg-red-500/10 text-red-500',
        },
    ]

    return (
        <div className="min-h-screen bg-background p-4 md:p-6 lg:p-8">
            <div className="mx-auto max-w-[1800px]">
                <header className="mb-8 flex flex-wrap items-center justify-between gap-4">
                    <div>
                        <h1 className="text-2xl font-extrabold tracking-tight md:text-3xl">
                            {t('reports.title')}
                        </h1>

                        <p className="mt-1 text-sm text-muted-foreground">
                            {t('reports.subtitle')}
                        </p>
                    </div>

                    <button
                        type="button"
                        onClick={() => void loadReports()}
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

                {/* Date range */}
                <section className="mb-6 rounded-2xl border border-border bg-card p-5 shadow-sm">
                    <div className="mb-4 flex items-center gap-2">
                        <CalendarDays size={20} className="text-primary" />
                        <h2 className="font-bold">
                            {t('reports.dateRange.title')}
                        </h2>
                    </div>

                    <div className="flex flex-wrap items-end gap-4">
                        <div className="flex flex-col gap-2">
                            <label
                                htmlFor="report-from-date"
                                className="text-sm font-medium text-muted-foreground"
                            >
                                {t('reports.dateRange.from')}
                            </label>

                            <input
                                id="report-from-date"
                                type="date"
                                value={fromDate}
                                max={toDate}
                                onChange={(event) => setFromDate(event.target.value)}
                                className="rounded-xl border border-border bg-background px-4 py-3 text-sm outline-none focus:border-primary"
                            />
                        </div>

                        <div className="flex flex-col gap-2">
                            <label
                                htmlFor="report-to-date"
                                className="text-sm font-medium text-muted-foreground"
                            >
                                {t('reports.dateRange.to')}
                            </label>

                            <input
                                id="report-to-date"
                                type="date"
                                value={toDate}
                                min={fromDate}
                                max={getToday()}
                                onChange={(event) => setToDate(event.target.value)}
                                className="rounded-xl border border-border bg-background px-4 py-3 text-sm outline-none focus:border-primary"
                            />
                        </div>

                        <button
                            type="button"
                            onClick={() => void loadReports(true)}
                            disabled={isLoading || isRefreshing || fromDate > toDate}
                            className="rounded-xl bg-primary px-5 py-3 text-sm font-semibold text-primary-foreground transition-opacity hover:opacity-90 disabled:cursor-not-allowed disabled:opacity-50"
                        >
                            {t('reports.dateRange.apply')}
                        </button>
                    </div>
                </section>

                {error && (
                    <div className="mb-6 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-destructive/30 bg-destructive/10 p-4 text-destructive">
                        <p>{error}</p>

                        <button
                            type="button"
                            onClick={() => void loadReports(true)}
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
                            <p>{t('reports.loading')}</p>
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

                        <ReportsDetails
                            sales={sales}
                            topProducts={topProducts}
                            expenses={expenses}
                            profitLoss={profitLoss}
                        />
                    </>
                )}
            </div>
        </div>
    )
}
