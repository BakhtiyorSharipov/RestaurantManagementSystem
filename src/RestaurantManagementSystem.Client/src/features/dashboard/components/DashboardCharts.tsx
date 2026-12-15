
import { useMemo } from 'react'
import { useTranslation } from 'react-i18next'

import type {
    DashboardBreakdownDto,
    DashboardOrderTypeBreakdownDto,
    DashboardSalesTrendDto,
    SalesTrendItemDto,
} from '../types/dashboard.types'

type SalesTrendPeriod = 0 | 1 | 2

interface DashboardChartsProps {
    salesTrend: DashboardSalesTrendDto | null
    breakdown: DashboardBreakdownDto | null
    orderTypes: DashboardOrderTypeBreakdownDto | null
    period: SalesTrendPeriod
}

const COLUMN_COLORS = [
    '#FFD60A',
    '#F97316',
    '#EF4444',
    '#22C55E',
    '#3B82F6',
    '#A855F7',
    '#EC4899',
]

const DAILY_TIME_SLOTS = Array.from(
    { length: 24 },
    (_, index) => `${String(index).padStart(2, '0')}:00`,
)

const LOCALE_MAP: Record<string, string> = {
    tg: 'tg-TJ',
    ru: 'ru-RU',
    en: 'en-US',
}

const WEEKDAY_NAMES: Record<string, string[]> = {
    tg: [
        'Душанбе',
        'Сешанбе',
        'Чоршанбе',
        'Панҷшанбе',
        'Ҷумъа',
        'Шанбе',
        'Якшанбе',
    ],
    ru: [
        'Пн',
        'Вт',
        'Ср',
        'Чт',
        'Пт',
        'Сб',
        'Вс',
    ],
    en: [
        'Mon',
        'Tue',
        'Wed',
        'Thu',
        'Fri',
        'Sat',
        'Sun',
    ],
}

function formatCurrency(value: number): string {
    return new Intl.NumberFormat('tg-TJ', {
        style: 'currency',
        currency: 'TJS',
        maximumFractionDigits: 2,
    }).format(value)
}

function formatCompactNumber(value: number): string {
    return new Intl.NumberFormat('tg-TJ', {
        notation: 'compact',
        maximumFractionDigits: 1,
    }).format(value)
}

function getTrendLabel(
    dateValue: string,
    period: SalesTrendPeriod,
    locale: string,
): string {
    const date = new Date(dateValue)

    if (Number.isNaN(date.getTime())) {
        return ''
    }

    if (period === 0) {
        return DAILY_TIME_SLOTS[date.getHours()]
    }

    if (period === 1) {
        const language = locale.split('-')[0]
        const weekdays = WEEKDAY_NAMES[language] ?? WEEKDAY_NAMES.tg

        // Convert Sunday-first JS index to Monday-first array index.
        const weekdayIndex = (date.getDay() + 6) % 7

        return weekdays[weekdayIndex]
    }

    return date.getDate().toString()
}

function getDailyItems(items: SalesTrendItemDto[]): SalesTrendItemDto[] {
    const hourlyItems = new Map<number, SalesTrendItemDto>()

    for (const item of items) {
        const date = new Date(item.periodStart)

        if (Number.isNaN(date.getTime())) {
            continue
        }

        hourlyItems.set(date.getHours(), item)
    }

    return DAILY_TIME_SLOTS.map((_, hour) => {
        const existingItem = hourlyItems.get(hour)

        if (existingItem) {
            return existingItem
        }

        return {
            periodStart: `1970-01-01T${DAILY_TIME_SLOTS[hour]}:00`,
            revenue: 0,
            ordersCount: 0,
        }
    })
}

function SalesTrendChart({
                             items,
                             period,
                             locale,
                         }: {
    items: SalesTrendItemDto[]
    period: SalesTrendPeriod
    locale: string
}) {
    const { t } = useTranslation()

    const chartItems = useMemo(
        () => period === 0 ? getDailyItems(items) : items,
        [items, period],
    )

    const width = 1000
    const height = 350

    const left = 75
    const right = 25
    const top = 25
    const bottom = 65

    const chartWidth = width - left - right
    const chartHeight = height - top - bottom

    const maxRevenue = Math.max(
        1,
        ...chartItems.map((item) => item.revenue),
    )

    const barSlotWidth = chartItems.length > 0
        ? chartWidth / chartItems.length
        : chartWidth

    const barWidth = Math.min(48, barSlotWidth * 0.62)

    const gridLines = Array.from({ length: 5 }, (_, index) => {
        const value = maxRevenue * (4 - index) / 4

        return {
            y: top + (chartHeight / 4) * index,
            value,
        }
    })

    const labelStep = Math.max(1, Math.ceil(chartItems.length / 12))

    const totalRevenue = chartItems.reduce(
        (total, item) => total + item.revenue,
        0,
    )

    const totalOrders = chartItems.reduce(
        (total, item) => total + item.ordersCount,
        0,
    )

    return (
        <div className="w-full">
            {chartItems.length === 0 ? (
                <p className="py-12 text-center text-sm text-muted-foreground">
                    {t('dashboard.noData')}
                </p>
            ) : (
                <>
                    <div className="w-full overflow-x-auto">
                        <svg
                            viewBox={`0 0 ${width} ${height}`}
                            className="h-auto min-w-[650px] w-full"
                            role="img"
                            aria-label={t('dashboard.charts.salesTrend')}
                        >
                            {/* Horizontal grid lines */}
                            {gridLines.map((line, index) => (
                                <g key={index}>
                                    <line
                                        x1={left}
                                        y1={line.y}
                                        x2={width - right}
                                        y2={line.y}
                                        stroke="currentColor"
                                        strokeOpacity="0.12"
                                        strokeDasharray="4 5"
                                    />

                                    <text
                                        x={left - 12}
                                        y={line.y + 4}
                                        textAnchor="end"
                                        fontSize="12"
                                        fill="currentColor"
                                        opacity="0.65"
                                    >
                                        {formatCompactNumber(line.value)}
                                    </text>
                                </g>
                            ))}

                            {/* Colored columns */}
                            {chartItems.map((item, index) => {
                                const barHeight =
                                    (item.revenue / maxRevenue) * chartHeight

                                const x =
                                    left +
                                    index * barSlotWidth +
                                    (barSlotWidth - barWidth) / 2

                                const y =
                                    top + chartHeight - barHeight

                                const label = period === 0
                                    ? DAILY_TIME_SLOTS[index]
                                    : getTrendLabel(
                                        item.periodStart,
                                        period,
                                        locale,
                                    )

                                const columnColor =
                                    COLUMN_COLORS[index % COLUMN_COLORS.length]

                                return (
                                    <g key={`${item.periodStart}-${index}`}>
                                        <rect
                                            x={x}
                                            y={y}
                                            width={barWidth}
                                            height={Math.max(barHeight, 2)}
                                            rx="6"
                                            fill={columnColor}
                                            className="transition-opacity duration-200 hover:opacity-75"
                                        >
                                            <title>
                                                {`${label}: ${formatCurrency(item.revenue)} | ${item.ordersCount} ${t('dashboard.charts.orders')}`}
                                            </title>
                                        </rect>

                                        {/* X-axis labels */}
                                        {index % labelStep === 0 && (
                                            <text
                                                x={x + barWidth / 2}
                                                y={height - 25}
                                                textAnchor="middle"
                                                fontSize="12"
                                                fill="currentColor"
                                                opacity="0.75"
                                            >
                                                {label}
                                            </text>
                                        )}
                                    </g>
                                )
                            })}
                        </svg>
                    </div>

                    {/* Chart summary */}
                    <div className="mt-4 flex flex-wrap items-center justify-between gap-3 border-t border-border pt-4">
                        <div>
                            <p className="text-xs text-muted-foreground">
                                {t('dashboard.charts.totalRevenue')}
                            </p>

                            <p className="mt-1 font-bold">
                                {formatCurrency(totalRevenue)}
                            </p>
                        </div>

                        <div>
                            <p className="text-xs text-muted-foreground">
                                {t('dashboard.charts.totalOrders')}
                            </p>

                            <p className="mt-1 font-bold">
                                {totalOrders}
                            </p>
                        </div>
                    </div>
                </>
            )}
        </div>
    )
}

function HorizontalBar({
                           label,
                           value,
                           maxValue,
                           color,
                       }: {
    label: string
    value: number
    maxValue: number
    color: string
}) {
    const percentage = maxValue > 0
        ? (value / maxValue) * 100
        : 0

    return (
        <div className="space-y-2">
            <div className="flex items-center justify-between gap-3 text-sm">
                <span className="truncate font-medium">
                    {label}
                </span>

                <span className="shrink-0 font-semibold">
                    {formatCurrency(value)}
                </span>
            </div>

            <div className="h-2.5 overflow-hidden rounded-full bg-muted">
                <div
                    className={`h-full rounded-full ${color}`}
                    style={{ width: `${percentage}%` }}
                />
            </div>
        </div>
    )
}

export default function DashboardCharts({
                                            salesTrend,
                                            breakdown,
                                            orderTypes,
                                            period,
                                        }: DashboardChartsProps) {
    const { t, i18n } = useTranslation()

    const language = i18n.language.split('-')[0]

    const locale = LOCALE_MAP[language] ?? 'tg-TJ'

    const revenueCategories = breakdown?.revenueByCategory ?? []
    const expenseCategories = breakdown?.expensesByCategory ?? []
    const orderTypeItems = orderTypes?.items ?? []

    const maxRevenue = Math.max(
        0,
        ...revenueCategories.map((item) => item.revenue),
    )

    const maxExpenses = Math.max(
        0,
        ...expenseCategories.map((item) => item.totalAmount),
    )

    const orderTypeNames: Record<number, string> = {
        0: t('orders.types.dineIn'),
        1: t('orders.types.takeaway'),
        2: t('orders.types.delivery'),
    }

    return (
        <div className="mt-8 space-y-6">
            {/* Sales trend */}
            <section className="rounded-2xl border border-border bg-card p-5 shadow-sm md:p-6">
                <div className="mb-6">
                    <h3 className="text-lg font-bold">
                        {t('dashboard.charts.salesTrend')}
                    </h3>

                    <p className="mt-1 text-sm text-muted-foreground">
                        {t('dashboard.charts.salesTrendDescription')}
                    </p>
                </div>

                <SalesTrendChart
                    items={salesTrend?.items ?? []}
                    period={period}
                    locale={locale}
                />
            </section>

            {/* Revenue and expenses */}
            <div className="grid grid-cols-1 gap-6 xl:grid-cols-2">
                <section className="rounded-2xl border border-border bg-card p-5 shadow-sm md:p-6">
                    <h3 className="mb-6 text-lg font-bold">
                        {t('dashboard.charts.revenueByCategory')}
                    </h3>

                    {revenueCategories.length === 0 ? (
                        <p className="py-8 text-center text-sm text-muted-foreground">
                            {t('dashboard.noData')}
                        </p>
                    ) : (
                        <div className="space-y-5">
                            {revenueCategories.map((item) => (
                                <HorizontalBar
                                    key={item.categoryId}
                                    label={item.categoryName}
                                    value={item.revenue}
                                    maxValue={maxRevenue}
                                    color="bg-blue-500"
                                />
                            ))}
                        </div>
                    )}
                </section>

                <section className="rounded-2xl border border-border bg-card p-5 shadow-sm md:p-6">
                    <h3 className="mb-6 text-lg font-bold">
                        {t('dashboard.charts.expensesByCategory')}
                    </h3>

                    {expenseCategories.length === 0 ? (
                        <p className="py-8 text-center text-sm text-muted-foreground">
                            {t('dashboard.noData')}
                        </p>
                    ) : (
                        <div className="space-y-5">
                            {expenseCategories.map((item) => (
                                <HorizontalBar
                                    key={item.categoryId}
                                    label={item.categoryName}
                                    value={item.totalAmount}
                                    maxValue={maxExpenses}
                                    color="bg-red-500"
                                />
                            ))}
                        </div>
                    )}
                </section>
            </div>

            {/* Order types */}
            <section className="rounded-2xl border border-border bg-card p-5 shadow-sm md:p-6">
                <h3 className="mb-6 text-lg font-bold">
                    {t('dashboard.charts.orderTypes')}
                </h3>

                {orderTypeItems.length === 0 ? (
                    <p className="py-8 text-center text-sm text-muted-foreground">
                        {t('dashboard.noData')}
                    </p>
                ) : (
                    <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
                        {orderTypeItems.map((item) => (
                            <div
                                key={item.orderType}
                                className="rounded-xl border border-border bg-background p-5"
                            >
                                <p className="text-sm text-muted-foreground">
                                    {orderTypeNames[item.orderType] ??
                                        t('common.unknown')}
                                </p>

                                <p className="mt-2 text-2xl font-extrabold">
                                    {item.ordersCount}
                                </p>

                                <p className="mt-1 text-sm font-medium">
                                    {formatCurrency(item.revenue)}
                                </p>

                                <div className="mt-4 h-2 overflow-hidden rounded-full bg-muted">
                                    <div
                                        className="h-full rounded-full bg-primary"
                                        style={{
                                            width: `${Math.min(100, Math.max(0, item.percentage))}%`,
                                        }}
                                    />
                                </div>

                                <p className="mt-2 text-xs text-muted-foreground">
                                    {item.percentage.toFixed(1)}%
                                </p>
                            </div>
                        ))}
                    </div>
                )}
            </section>
        </div>
    )
}
