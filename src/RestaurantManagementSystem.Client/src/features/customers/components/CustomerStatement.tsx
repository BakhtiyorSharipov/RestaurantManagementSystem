import { useCallback, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { Printer } from 'lucide-react'

import customerApi from '../../../services/api/customerApi'
import { getApiErrorMessage } from '../../../utils/apiError'
import { useLoadEffect } from '../../../hooks/useLoadEffect'
import type { CustomerStatementDto } from '../types/customer.types'
import { printA4 } from '../../../utils/printA4'
import { formatMoney, inputClass, secondaryButton } from './format'

interface CustomerStatementProps {
    customerId: string
    canCancelPayments: boolean
    /** Changes when a payment is recorded, so the statement reloads. */
    version: number
    onChanged: () => void
}

/** Orders bought on account and payments in a period, with the balance before and after. */
export default function CustomerStatement({ customerId, canCancelPayments, version, onChanged }: CustomerStatementProps) {
    const { t, i18n } = useTranslation()
    const [fromDate, setFromDate] = useState('')
    const [toDate, setToDate] = useState('')
    const [statement, setStatement] = useState<CustomerStatementDto | null>(null)
    const [error, setError] = useState<string | null>(null)

    const load = useCallback(async () => {
        try {
            setError(null)
            setStatement(await customerApi.getStatement(customerId, fromDate, toDate))
        } catch (loadError) {
            setError(getApiErrorMessage(loadError, t('customers.errors.loadFailed')))
        }
    // version reloads after a payment.
    // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [customerId, fromDate, toDate, t, version])

    useLoadEffect(load)

    const cancelPayment = async (paymentId: string) => {
        const reason = window.prompt(t('customers.statement.cancelReason'))
        if (!reason?.trim()) return
        try {
            await customerApi.cancelPayment(customerId, paymentId, reason.trim())
            onChanged()
        } catch (cancelError) {
            setError(getApiErrorMessage(cancelError, t('customers.errors.saveFailed')))
        }
    }

    const formatTime = (value: string) =>
        new Date(value).toLocaleString(i18n.language, { dateStyle: 'short', timeStyle: 'short' })

    return (
        <div className="space-y-3">
            <div className="flex flex-wrap items-end gap-2 print:hidden">
                <label className="text-sm">
                    {t('customers.statement.from')}
                    <input type="date" className={`${inputClass} mt-1`} value={fromDate}
                        onChange={(event) => setFromDate(event.target.value)} />
                </label>
                <label className="text-sm">
                    {t('customers.statement.to')}
                    <input type="date" className={`${inputClass} mt-1`} value={toDate}
                        onChange={(event) => setToDate(event.target.value)} />
                </label>
                <button type="button" className={secondaryButton} onClick={printA4}>
                    <Printer size={16} /> {t('customers.statement.print')}
                </button>
            </div>

            {error && <p className="text-sm text-red-500">{error}</p>}

            {statement && (
                <div className="a4-print-area">
                    <p className="text-sm text-text-secondary">
                        {statement.customerName} · {statement.fromDate} — {statement.toDate}
                    </p>
                    <table className="mt-2 w-full text-sm">
                        <thead>
                            <tr className="border-b border-white/10 text-left text-text-secondary">
                                <th className="py-2">{t('customers.statement.date')}</th>
                                <th className="py-2">{t('customers.statement.entry')}</th>
                                <th className="py-2 text-right">{t('customers.statement.amount')}</th>
                                <th className="print:hidden" />
                            </tr>
                        </thead>
                        <tbody>
                            <tr className="border-b border-white/5">
                                <td className="py-2" colSpan={2}>{t('customers.statement.opening')}</td>
                                <td className="py-2 text-right font-medium">{formatMoney(statement.openingBalance)}</td>
                                <td className="print:hidden" />
                            </tr>
                            {statement.entries.map((entry) => (
                                <tr
                                    key={`${entry.kind}-${entry.orderId ?? entry.paymentId}`}
                                    className={`border-b border-white/5 ${entry.isCancelled ? 'text-text-secondary line-through' : ''}`}
                                >
                                    <td className="py-2 whitespace-nowrap">{formatTime(entry.atUtc)}</td>
                                    <td className="py-2">
                                        {entry.kind === 'Order' ? (
                                            <Link to={`/orders/${entry.orderId}`} className="hover:underline">
                                                {t('customers.statement.order', { number: entry.orderNumber })}
                                            </Link>
                                        ) : (
                                            <>
                                                {t('customers.statement.payment')} ·{' '}
                                                {entry.method === 0 ? t('cashier.cash') : entry.provider ?? t('cashier.nonCash')}
                                            </>
                                        )}
                                        {entry.note && <span className="block text-xs text-text-secondary no-underline">{entry.note}</span>}
                                    </td>
                                    <td className="py-2 text-right">{formatMoney(entry.amount)}</td>
                                    <td className="py-2 text-right print:hidden">
                                        {canCancelPayments && entry.kind === 'Payment' && !entry.isCancelled && entry.paymentId && (
                                            <button
                                                type="button"
                                                className="text-xs text-red-400 hover:underline"
                                                onClick={() => void cancelPayment(entry.paymentId!)}
                                            >
                                                {t('customers.statement.cancelPayment')}
                                            </button>
                                        )}
                                    </td>
                                </tr>
                            ))}
                            <tr>
                                <td className="py-2 font-semibold" colSpan={2}>{t('customers.statement.closing')}</td>
                                <td className="py-2 text-right font-semibold">{formatMoney(statement.closingBalance)}</td>
                                <td className="print:hidden" />
                            </tr>
                        </tbody>
                    </table>
                    {statement.entries.length === 0 && (
                        <p className="py-3 text-center text-sm text-text-secondary">{t('customers.statement.empty')}</p>
                    )}
                </div>
            )}
        </div>
    )
}
