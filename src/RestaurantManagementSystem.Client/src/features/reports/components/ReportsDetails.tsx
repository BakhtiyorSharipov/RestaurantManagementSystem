
import { useTranslation } from 'react-i18next'
import {
    ShoppingBag,
    XCircle,
    ChartNoAxesCombined,
    Receipt,
} from 'lucide-react'

import type {
    SalesReportDto,
    TopProductsReportDto,
    ExpensesReportDto,
    ProfitLossReportDto,
} from '../types/report.types'
import { formatQuantity } from '../../../utils/units'
import { useRestaurantSettings } from '../../../app/providers/RestaurantSettingsProvider'

interface ReportsDetailsProps {
    sales: SalesReportDto | null
    topProducts: TopProductsReportDto | null
    expenses: ExpensesReportDto | null
    profitLoss: ProfitLossReportDto | null
}

function formatCurrency(value: number): string {
    return new Intl.NumberFormat('tg-TJ', {
        style: 'currency',
        currency: 'TJS',
        maximumFractionDigits: 2,
    }).format(value)
}

function StatCard({
                      title,
                      value,
                      icon: Icon,
                      iconClassName,
                  }: {
    title: string
    value: string
    icon: React.ElementType
    iconClassName: string
}) {
    return (
        <div className="rounded-xl border border-border bg-background p-4">
            <div className="flex items-center justify-between gap-3">
                <p className="text-sm text-muted-foreground">
                    {title}
                </p>

                <div className={`flex h-9 w-9 items-center justify-center rounded-lg ${iconClassName}`}>
                    <Icon size={18} />
                </div>
            </div>

            <p className="mt-3 text-2xl font-bold">
                {value}
            </p>
        </div>
    )
}

function HorizontalBar({
                           label,
                           value,
                           maxValue,
                       }: {
    label: string
    value: number
    maxValue: number
}) {
    const percentage = maxValue > 0
        ? Math.min(100, (value / maxValue) * 100)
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
                    className="h-full rounded-full bg-red-500 transition-all"
                    style={{ width: `${percentage}%` }}
                />
            </div>
        </div>
    )
}

export default function ReportsDetails({
                                           sales,
                                           topProducts,
                                           expenses,
                                           profitLoss,
                                       }: ReportsDetailsProps) {
    const { t } = useTranslation()
    const { settings } = useRestaurantSettings()
    const customerSales = sales?.customers
    // Shown when the owner wants customer sales apart and there is something to show.
    const showCustomers =
        (settings?.separateCustomerSales ?? true) &&
        !!customerSales &&
        (customerSales.customerOrdersCount > 0 || customerSales.paymentsReceived > 0)

    const expenseCategories = expenses?.categories ?? []
    const products = topProducts?.products ?? []
    const inCombos = topProducts?.inCombos ?? []

    const maxExpenses = Math.max(
        0,
        ...expenseCategories.map((item) => item.totalAmount),
    )

    const profitRows = [
        {
            label: t('reports.profitLoss.revenue'),
            value: profitLoss?.revenue ?? 0,
            className: 'text-green-600',
        },
        {
            label: t('reports.profitLoss.cogs'),
            value: -(profitLoss?.costOfGoodsSold ?? 0),
            className: 'text-red-500',
        },
        {
            label: t('reports.profitLoss.grossProfit'),
            value: profitLoss?.grossProfit ?? 0,
            className: 'font-bold',
        },
        {
            label: t('reports.profitLoss.expenses'),
            value: -(profitLoss?.totalExpenses ?? 0),
            className: 'text-red-500',
        },
    ]

    const netProfit = profitLoss?.netProfit ?? 0

    return (
        <div className="mt-6 space-y-6">
            {/* Sales statistics */}
            <section className="rounded-2xl border border-border bg-card p-5 shadow-sm md:p-6">
                <div className="mb-5 flex items-center gap-2">
                    <ChartNoAxesCombined size={20} className="text-primary" />
                    <h2 className="text-lg font-bold">
                        {t('reports.sales.title')}
                    </h2>
                </div>

                <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
                    <StatCard
                        title={t('reports.sales.completedOrders')}
                        value={(sales?.completedOrdersCount ?? 0).toLocaleString('tg-TJ')}
                        icon={ShoppingBag}
                        iconClassName="bg-green-500/10 text-green-500"
                    />

                    <StatCard
                        title={t('reports.sales.cancelledOrders')}
                        value={(sales?.cancelledOrdersCount ?? 0).toLocaleString('tg-TJ')}
                        icon={XCircle}
                        iconClassName="bg-red-500/10 text-red-500"
                    />

                    <StatCard
                        title={t('reports.sales.averageOrderValue')}
                        value={formatCurrency(sales?.averageOrderValue ?? 0)}
                        icon={Receipt}
                        iconClassName="bg-blue-500/10 text-blue-500"
                    />
                </div>

                {/* Revenue by payment type: cash, non-cash and each provider */}
                {(sales?.byPayment?.length ?? 0) > 0 && (
                    <div className="mt-5">
                        <h3 className="mb-2 text-sm font-semibold text-muted-foreground">
                            {t('reports.sales.byPayment')}
                        </h3>
                        <ul className="divide-y divide-border rounded-xl border border-border">
                            {sales!.byPayment!.map((row) => (
                                <li
                                    key={`${row.method}-${row.provider ?? ''}`}
                                    className="flex items-center justify-between gap-4 px-4 py-3 text-sm"
                                >
                                    <span>
                                        {row.method === 0
                                            ? t('cashier.cash')
                                            : row.method === 2
                                                ? t('cashier.payLater')
                                                : row.provider ?? t('cashier.nonCash')}
                                        <span className="ml-2 text-muted-foreground">
                                            ({t('reports.sales.ordersCount', { count: row.ordersCount })})
                                        </span>
                                    </span>
                                    <span className="font-semibold">{formatCurrency(row.amount)}</span>
                                </li>
                            ))}
                        </ul>
                    </div>
                )}

                {showCustomers && customerSales && (
                    <div className="mt-5">
                        <h3 className="mb-2 text-sm font-semibold text-muted-foreground">
                            {t('reports.customers.title')}
                        </h3>
                        <div className="grid gap-3 sm:grid-cols-3">
                            <div className="rounded-xl border border-border p-4">
                                <p className="text-xs text-muted-foreground">{t('reports.customers.walkIn')}</p>
                                <p className="mt-1 text-lg font-semibold">{formatCurrency(customerSales.walkInRevenue)}</p>
                                <p className="text-xs text-muted-foreground">
                                    {t('reports.sales.ordersCount', { count: customerSales.walkInOrdersCount })}
                                </p>
                            </div>
                            <div className="rounded-xl border border-border p-4">
                                <p className="text-xs text-muted-foreground">{t('reports.customers.regular')}</p>
                                <p className="mt-1 text-lg font-semibold">{formatCurrency(customerSales.customerRevenue)}</p>
                                <p className="text-xs text-muted-foreground">
                                    {t('reports.sales.ordersCount', { count: customerSales.customerOrdersCount })}
                                    {customerSales.onAccountRevenue > 0 &&
                                        ` · ${t('reports.customers.onAccount')}: ${formatCurrency(customerSales.onAccountRevenue)}`}
                                </p>
                            </div>
                            <div className="rounded-xl border border-border p-4">
                                <p className="text-xs text-muted-foreground">{t('reports.customers.paymentsReceived')}</p>
                                <p className="mt-1 text-lg font-semibold">{formatCurrency(customerSales.paymentsReceived)}</p>
                                <p className="text-xs text-muted-foreground">
                                    {customerSales.paymentsReceivedByMethod
                                        .map((row) => `${row.method === 0 ? t('cashier.cash') : row.provider ?? t('cashier.nonCash')}: ${formatCurrency(row.amount)}`)
                                        .join(' · ') || t('reports.customers.paymentsReceivedHint')}
                                </p>
                            </div>
                        </div>
                        {customerSales.byCustomer.length > 0 && (
                            <ul className="mt-3 divide-y divide-border rounded-xl border border-border">
                                {customerSales.byCustomer.map((row) => (
                                    <li key={row.customerId} className="flex items-center justify-between gap-4 px-4 py-3 text-sm">
                                        <span>
                                            {row.customerName}
                                            <span className="ml-2 text-muted-foreground">
                                                ({t('reports.sales.ordersCount', { count: row.ordersCount })})
                                            </span>
                                        </span>
                                        <span className="text-right">
                                            <span className="font-semibold">{formatCurrency(row.revenue)}</span>
                                            {row.onAccount > 0 && (
                                                <span className="block text-xs text-muted-foreground">
                                                    {t('reports.customers.onAccount')}: {formatCurrency(row.onAccount)}
                                                </span>
                                            )}
                                        </span>
                                    </li>
                                ))}
                            </ul>
                        )}
                    </div>
                )}
            </section>

            {/* Top products */}
            <section className="rounded-2xl border border-border bg-card p-5 shadow-sm md:p-6">
                <div className="mb-5 flex items-center gap-2">
                    <ShoppingBag size={20} className="text-primary" />
                    <h2 className="text-lg font-bold">
                        {t('reports.topProducts.title')}
                    </h2>
                </div>

                {products.length === 0 ? (
                    <p className="py-8 text-center text-sm text-muted-foreground">
                        {t('reports.noData')}
                    </p>
                ) : (
                    <div className="overflow-x-auto">
                        <table className="w-full min-w-[500px] text-sm">
                            <thead>
                            <tr className="border-b border-border text-left text-muted-foreground">
                                <th className="px-3 py-3 font-medium">
                                    {t('reports.topProducts.product')}
                                </th>
                                <th className="px-3 py-3 text-right font-medium">
                                    {t('reports.topProducts.quantity')}
                                </th>
                                <th className="px-3 py-3 text-right font-medium">
                                    {t('reports.topProducts.revenue')}
                                </th>
                            </tr>
                            </thead>

                            <tbody>
                            {products.map((product, index) => (
                                <tr
                                    key={product.productId}
                                    className="border-b border-border last:border-0 hover:bg-muted/30"
                                >
                                    <td className="px-3 py-4">
                                        <div className="flex items-center gap-3">
                                                <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-lg bg-muted text-xs font-bold">
                                                    {index + 1}
                                                </span>

                                            <span className="font-medium">
                                                    {product.productName}
                                                </span>
                                        </div>
                                    </td>

                                    <td className="px-3 py-4 text-right tabular-nums">
                                        {formatQuantity(product.quantitySold, product.unit)}
                                    </td>

                                    <td className="px-3 py-4 text-right font-semibold tabular-nums">
                                        {formatCurrency(product.totalRevenue)}
                                    </td>
                                </tr>
                            ))}
                            </tbody>
                        </table>
                    </div>
                )}

                {inCombos.length > 0 && (
                    <div className="mt-6">
                        <h3 className="text-sm font-semibold">{t('reports.topProducts.inCombosTitle')}</h3>
                        <p className="mb-2 text-xs text-muted-foreground">{t('reports.topProducts.inCombosHint')}</p>
                        <ul className="divide-y divide-border text-sm">
                            {inCombos.map((item) => (
                                <li key={`${item.productId}-${item.unit}`} className="flex justify-between gap-3 py-2">
                                    <span>{item.productName}</span>
                                    <span className="tabular-nums">{formatQuantity(item.quantitySold, item.unit)}</span>
                                </li>
                            ))}
                        </ul>
                    </div>
                )}
            </section>

            {/* Expenses by category */}
            <section className="rounded-2xl border border-border bg-card p-5 shadow-sm md:p-6">
                <div className="mb-5 flex items-center gap-2">
                    <Receipt size={20} className="text-primary" />
                    <h2 className="text-lg font-bold">
                        {t('reports.expenses.title')}
                    </h2>
                </div>

                {expenseCategories.length === 0 ? (
                    <p className="py-8 text-center text-sm text-muted-foreground">
                        {t('reports.noData')}
                    </p>
                ) : (
                    <div className="space-y-5">
                        {expenseCategories.map((category) => (
                            <div
                                key={category.categoryId}
                                className="space-y-1"
                            >
                                <HorizontalBar
                                    label={category.categoryName}
                                    value={category.totalAmount}
                                    maxValue={maxExpenses}
                                />

                                <p className="text-xs text-muted-foreground">
                                    {category.expensesCount}{' '}
                                    {t('reports.expenses.count')}
                                </p>
                            </div>
                        ))}
                    </div>
                )}

                <div className="mt-6 flex items-center justify-between border-t border-border pt-4">
                    <span className="font-semibold">
                        {t('reports.expenses.total')}
                    </span>

                    <span className="text-lg font-extrabold">
                        {formatCurrency(expenses?.totalExpenses ?? 0)}
                    </span>
                </div>
            </section>

            {/* Profit and loss */}
            <section className="rounded-2xl border border-border bg-card p-5 shadow-sm md:p-6">
                <div className="mb-5 flex items-center gap-2">
                    <ChartNoAxesCombined size={20} className="text-primary" />
                    <h2 className="text-lg font-bold">
                        {t('reports.profitLoss.title')}
                    </h2>
                </div>

                <div className="max-w-2xl space-y-4">
                    {profitRows.map((row, index) => (
                        <div
                            key={index}
                            className="flex items-center justify-between gap-4 border-b border-border pb-3"
                        >
                            <span className={`text-sm ${row.className}`}>
                                {row.label}
                            </span>

                            <span className={`shrink-0 text-sm tabular-nums ${row.className}`}>
                                {formatCurrency(row.value)}
                            </span>
                        </div>
                    ))}

                    <div className="flex items-center justify-between gap-4 rounded-xl bg-muted/50 p-4">
                        <span className="font-bold">
                            {t('reports.profitLoss.netProfit')}
                        </span>

                        <span className={`text-xl font-extrabold tabular-nums ${
                            netProfit >= 0 ? 'text-green-600' : 'text-red-500'
                        }`}>
                            {formatCurrency(netProfit)}
                        </span>
                    </div>
                </div>
            </section>
        </div>
    )
}
