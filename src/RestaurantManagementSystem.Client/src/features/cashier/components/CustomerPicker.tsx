import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Search, UserPlus, UserRound, Wallet, X } from 'lucide-react'

import customerApi from '../../../services/api/customerApi'
import { useDebouncedValue } from '../../../hooks/useDebouncedValue'
import { useLatestRequest } from '../../../hooks/useLatestRequest'
import type { CustomerDto, CustomerListDto } from '../../customers/types/customer.types'
import CustomerFormDialog from '../../customers/components/CustomerFormDialog'
import CustomerPaymentDialog from '../../customers/components/CustomerPaymentDialog'
import { formatMoney } from '../../customers/components/format'

interface CustomerPickerProps {
    customer: CustomerDto | null
    /** Managers may let a new customer pay later; a cashier only adds contact details. */
    canManageAccount: boolean
    payLaterEnabled: boolean
    disabled: boolean
    onSelect: (customerId: string) => void
    onClear: () => void
    /** After a payment on account, so the balance shown is fresh. */
    onBalanceChanged: () => void
}

/** Finds a regular customer by phone or name, or adds one, for the order on the till. */
export default function CustomerPicker({
    customer,
    canManageAccount,
    payLaterEnabled,
    disabled,
    onSelect,
    onClear,
    onBalanceChanged,
}: CustomerPickerProps) {
    const { t } = useTranslation()
    const isLatest = useLatestRequest()
    const [search, setSearch] = useState('')
    const debounced = useDebouncedValue(search.trim(), 250)
    const [results, setResults] = useState<CustomerListDto[]>([])
    const [isAdding, setIsAdding] = useState(false)
    const [isPaying, setIsPaying] = useState(false)

    useEffect(() => {
        if (debounced.length < 2) {
            return
        }
        const stillLatest = isLatest()
        customerApi
            .getCustomers({ search: debounced, pageSize: 8 })
            .then((response) => {
                if (stillLatest()) setResults(response.items)
            })
            .catch(() => {
                if (stillLatest()) setResults([])
            })
    }, [debounced, isLatest])

    const visibleResults = debounced.length < 2 ? [] : results

    const pick = (id: string) => {
        setSearch('')
        setResults([])
        onSelect(id)
    }

    if (customer) {
        return (
            <div className="rounded-xl border border-brand-yellow/40 bg-brand-yellow/5 p-3">
                <div className="flex items-start gap-3">
                    <UserRound size={18} className="mt-0.5 shrink-0 text-brand-yellow" />
                    <div className="min-w-0 flex-1">
                        <p className="truncate font-semibold">{customer.name}</p>
                        <p className="truncate text-xs text-text-secondary">
                            {[customer.phone, customer.address].filter(Boolean).join(' · ')}
                        </p>
                        <p className="mt-1 text-xs">
                            {t('customers.balance')}:{' '}
                            <span className={customer.balance > 0 ? 'font-semibold text-red-400' : 'font-semibold'}>
                                {formatMoney(customer.balance)}
                            </span>
                            {customer.prices.length > 0 && ` · ${t('cashier.customerPrices', { count: customer.prices.length })}`}
                            {payLaterEnabled && customer.allowPayLater && ` · ${t('customers.payLaterBadge')}`}
                        </p>
                    </div>
                    <button
                        type="button"
                        onClick={onClear}
                        disabled={disabled}
                        aria-label={t('cashier.removeCustomer')}
                        className="rounded-lg p-1.5 text-text-secondary transition hover:bg-white/5 disabled:opacity-50"
                    >
                        <X size={16} />
                    </button>
                </div>
                {(customer.balance > 0 || customer.allowPayLater) && (
                    <button
                        type="button"
                        onClick={() => setIsPaying(true)}
                        className="mt-2 inline-flex items-center gap-2 rounded-lg border border-white/10 px-3 py-1.5 text-xs font-medium transition hover:bg-white/5"
                    >
                        <Wallet size={14} /> {t('customers.payment.take')}
                    </button>
                )}
                {isPaying && (
                    <CustomerPaymentDialog
                        customer={customer}
                        onClose={() => setIsPaying(false)}
                        onSaved={() => {
                            setIsPaying(false)
                            onBalanceChanged()
                        }}
                    />
                )}
            </div>
        )
    }

    return (
        <div className="relative">
            <div className="flex gap-2">
                <div className="relative flex-1">
                    <Search size={16} className="absolute left-3 top-1/2 -translate-y-1/2 text-text-secondary" />
                    <input
                        type="text"
                        value={search}
                        disabled={disabled}
                        onChange={(event) => setSearch(event.target.value)}
                        placeholder={t('cashier.findCustomer')}
                        aria-label={t('cashier.findCustomer')}
                        className="w-full rounded-lg border border-white/10 bg-surface-light py-2 pl-9 pr-3 text-sm text-text-primary outline-none focus:border-brand-yellow disabled:opacity-60"
                    />
                </div>
                <button
                    type="button"
                    onClick={() => setIsAdding(true)}
                    disabled={disabled}
                    aria-label={t('cashier.addCustomer')}
                    title={t('cashier.addCustomer')}
                    className="rounded-lg border border-white/10 px-3 text-text-secondary transition hover:bg-white/5 disabled:opacity-50"
                >
                    <UserPlus size={16} />
                </button>
            </div>

            {visibleResults.length > 0 && (
                <ul className="absolute z-20 mt-1 max-h-64 w-full overflow-y-auto rounded-lg border border-white/10 bg-surface shadow-xl">
                    {visibleResults.map((item) => (
                        <li key={item.id}>
                            <button
                                type="button"
                                onClick={() => pick(item.id)}
                                className="flex w-full items-center justify-between gap-3 px-3 py-2 text-left text-sm transition hover:bg-white/5"
                            >
                                <span className="min-w-0">
                                    <span className="block truncate font-medium">{item.name}</span>
                                    <span className="block truncate text-xs text-text-secondary">{item.phone ?? ''}</span>
                                </span>
                                {item.balance !== 0 && (
                                    <span className={`shrink-0 text-xs ${item.balance > 0 ? 'text-red-400' : ''}`}>
                                        {formatMoney(item.balance)}
                                    </span>
                                )}
                            </button>
                        </li>
                    ))}
                </ul>
            )}
            {debounced.length >= 2 && visibleResults.length === 0 && (
                <p className="mt-1 text-xs text-text-secondary">{t('cashier.noCustomerFound')}</p>
            )}

            {isAdding && (
                <CustomerFormDialog
                    customer={null}
                    canManageAccount={canManageAccount}
                    initialPhone={/^[\d\s+()-]+$/.test(search.trim()) ? search.trim() : ''}
                    onClose={() => setIsAdding(false)}
                    onSaved={(saved) => {
                        setIsAdding(false)
                        pick(saved.id)
                    }}
                />
            )}
        </div>
    )
}
