import { useCallback, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { AlertCircle, Plus, RefreshCw, Search, UserRound, Wallet } from 'lucide-react'

import customerApi from '../../../services/api/customerApi'
import productApi from '../../../services/api/productApi'
import { fetchAllPages } from '../../../services/api/pagination'
import { getApiErrorMessage } from '../../../utils/apiError'
import { useDebouncedValue } from '../../../hooks/useDebouncedValue'
import { useLatestRequest } from '../../../hooks/useLatestRequest'
import { useLoadEffect } from '../../../hooks/useLoadEffect'
import { useRestaurantSettings } from '../../../app/providers/RestaurantSettingsProvider'
import type { ProductListDto } from '../../products/types/product.types'
import type { CustomerDto, CustomerListDto } from '../types/customer.types'
import CustomerFormDialog from '../components/CustomerFormDialog'
import CustomerPaymentDialog from '../components/CustomerPaymentDialog'
import CustomerPricesEditor from '../components/CustomerPricesEditor'
import CustomerStatement from '../components/CustomerStatement'
import Modal from '../components/Modal'
import RegularOrdersEditor from '../components/RegularOrdersEditor'
import { formatMoney, inputClass, primaryButton, secondaryButton } from '../components/format'

type StatusFilter = 'active' | 'inactive' | 'all'
type Tab = 'statement' | 'prices' | 'regular'

/** Regular customers (shops, offices, people): prices, regular orders, pay later and statements. */
export default function CustomersPage() {
    const { t } = useTranslation()
    const { settings } = useRestaurantSettings()
    const isLatest = useLatestRequest()

    const [search, setSearch] = useState('')
    const debouncedSearch = useDebouncedValue(search)
    const [status, setStatus] = useState<StatusFilter>('active')
    const [page, setPage] = useState(1)
    const [customers, setCustomers] = useState<CustomerListDto[]>([])
    const [totalPages, setTotalPages] = useState(1)
    const [isLoading, setIsLoading] = useState(true)
    const [error, setError] = useState<string | null>(null)
    const [reloadCount, setReloadCount] = useState(0)

    const [editing, setEditing] = useState<CustomerListDto | CustomerDto | 'new' | null>(null)
    const [selected, setSelected] = useState<CustomerDto | null>(null)
    const [tab, setTab] = useState<Tab>('statement')
    const [paying, setPaying] = useState(false)
    const [statementVersion, setStatementVersion] = useState(0)
    const [products, setProducts] = useState<ProductListDto[]>([])

    const loadCustomers = useCallback(async () => {
        const stillLatest = isLatest()
        try {
            setIsLoading(true)
            setError(null)
            const response = await customerApi.getCustomers({
                page,
                search: debouncedSearch.trim() || undefined,
                isActive: status === 'all' ? undefined : status === 'active',
            })
            if (!stillLatest()) return
            setCustomers(response.items)
            setTotalPages(Math.max(1, response.totalPages))
        } catch (loadError) {
            if (stillLatest()) setError(getApiErrorMessage(loadError, t('customers.errors.loadFailed')))
        } finally {
            if (stillLatest()) setIsLoading(false)
        }
    // reloadCount runs the loader again after a change.
    // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [page, debouncedSearch, status, t, isLatest, reloadCount])

    useLoadEffect(loadCustomers)

    const loadProducts = useCallback(async () => {
        try {
            setProducts(await fetchAllPages((productPage) => productApi.getProducts({ page: productPage })))
        } catch {
            // The editors show an empty product list; the rest of the page still works.
        }
    }, [])

    useLoadEffect(loadProducts)

    const openCustomer = async (id: string, nextTab?: Tab) => {
        try {
            setError(null)
            const customer = await customerApi.getCustomer(id)
            setSelected(customer)
            if (nextTab) setTab(nextTab)
        } catch (loadError) {
            setError(getApiErrorMessage(loadError, t('customers.errors.loadFailed')))
        }
    }

    const refreshSelected = async () => {
        if (selected) await openCustomer(selected.id)
        setReloadCount((count) => count + 1)
    }

    const toggleActive = async (customer: CustomerListDto) => {
        try {
            await customerApi.setActive(customer.id, !customer.isActive)
            setSelected(null)
            setReloadCount((count) => count + 1)
        } catch (toggleError) {
            setError(getApiErrorMessage(toggleError, t('customers.errors.saveFailed')))
        }
    }

    const totalOwed = customers.reduce((sum, customer) => sum + Math.max(0, customer.balance), 0)

    return (
        <div className="space-y-6">
            <div className="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
                <div>
                    <h1 className="text-2xl font-bold text-text-primary">{t('customers.title')}</h1>
                    <p className="mt-1 text-sm text-text-secondary">{t('customers.subtitle')}</p>
                </div>
                <div className="flex items-center gap-2">
                    <button type="button" className={secondaryButton} disabled={isLoading}
                        onClick={() => setReloadCount((count) => count + 1)}>
                        <RefreshCw size={16} className={isLoading ? 'animate-spin' : ''} />
                        {t('common.refresh')}
                    </button>
                    <button type="button" className={primaryButton} onClick={() => setEditing('new')}>
                        <Plus size={17} /> {t('customers.add')}
                    </button>
                </div>
            </div>

            {!settings?.payLaterEnabled && (
                <p className="rounded-xl border border-white/10 bg-surface p-3 text-sm text-text-secondary">
                    {t('customers.payLaterOff')}
                </p>
            )}

            <div className="rounded-2xl border border-white/10 bg-surface p-4">
                <div className="grid grid-cols-1 gap-3 md:grid-cols-[1fr_auto]">
                    <div className="relative">
                        <Search size={17} className="absolute left-3 top-1/2 -translate-y-1/2 text-text-secondary" />
                        <input
                            type="text"
                            value={search}
                            onChange={(event) => {
                                setSearch(event.target.value)
                                setPage(1)
                            }}
                            placeholder={t('customers.search')}
                            className={`${inputClass} pl-10`}
                        />
                    </div>
                    <select
                        value={status}
                        onChange={(event) => {
                            setStatus(event.target.value as StatusFilter)
                            setPage(1)
                        }}
                        className={inputClass}
                        aria-label={t('common.status')}
                    >
                        <option value="active">{t('common.active')}</option>
                        <option value="inactive">{t('common.inactive')}</option>
                        <option value="all">{t('common.allStatuses')}</option>
                    </select>
                </div>
            </div>

            {error && (
                <div className="flex items-start gap-3 rounded-xl border border-red-500/20 bg-red-500/10 p-4 text-sm text-red-500">
                    <AlertCircle size={18} className="mt-0.5 shrink-0" />
                    <p className="flex-1">{error}</p>
                </div>
            )}

            <div className="overflow-hidden rounded-2xl border border-white/10 bg-surface">
                <div className="flex items-center justify-between border-b border-white/10 px-5 py-4">
                    <h2 className="font-semibold text-text-primary">{t('customers.list')}</h2>
                    {totalOwed > 0 && (
                        <p className="text-sm text-text-secondary">
                            {t('customers.owedOnPage')}: <span className="font-semibold text-text-primary">{formatMoney(totalOwed)}</span>
                        </p>
                    )}
                </div>

                {customers.length === 0 && !isLoading ? (
                    <p className="p-8 text-center text-sm text-text-secondary">{t('customers.empty')}</p>
                ) : (
                    <ul className="divide-y divide-white/10">
                        {customers.map((customer) => (
                            <li key={customer.id}>
                                <button
                                    type="button"
                                    onClick={() => void openCustomer(customer.id, 'statement')}
                                    className={`flex w-full flex-wrap items-center gap-4 px-5 py-3 text-left transition hover:bg-white/5 ${customer.isActive ? '' : 'opacity-60'}`}
                                >
                                    <span className="rounded-xl bg-brand-yellow/10 p-2.5 text-brand-yellow">
                                        <UserRound size={18} />
                                    </span>
                                    <span className="min-w-40 flex-1">
                                        <span className="block font-medium text-text-primary">{customer.name}</span>
                                        <span className="block text-xs text-text-secondary">
                                            {[customer.phone, customer.address].filter(Boolean).join(' · ') || '—'}
                                        </span>
                                    </span>
                                    {customer.allowPayLater && (
                                        <span className="rounded-full bg-blue-500/10 px-2.5 py-1 text-xs text-blue-400">
                                            {t('customers.payLaterBadge')}
                                        </span>
                                    )}
                                    <span className="w-32 text-right">
                                        <span className={`block font-semibold ${customer.balance > 0 ? 'text-red-400' : 'text-text-primary'}`}>
                                            {formatMoney(customer.balance)}
                                        </span>
                                        <span className="block text-xs text-text-secondary">{t('customers.balance')}</span>
                                    </span>
                                </button>
                            </li>
                        ))}
                    </ul>
                )}

                {totalPages > 1 && (
                    <div className="flex items-center justify-end gap-2 border-t border-white/10 px-5 py-3 text-sm">
                        <button type="button" className={secondaryButton} disabled={page <= 1}
                            onClick={() => setPage((current) => current - 1)}>{t('common.previous')}</button>
                        <span>{t('common.page')} {page} {t('common.of')} {totalPages}</span>
                        <button type="button" className={secondaryButton} disabled={page >= totalPages}
                            onClick={() => setPage((current) => current + 1)}>{t('common.next')}</button>
                    </div>
                )}
            </div>

            {selected && (
                <Modal title={selected.name} onClose={() => setSelected(null)} wide>
                    <div className="space-y-4">
                        <div className="flex flex-wrap items-start justify-between gap-3">
                            <div className="text-sm text-text-secondary">
                                <p>{[selected.phone, selected.address].filter(Boolean).join(' · ') || '—'}</p>
                                {selected.notes && <p className="mt-1">{selected.notes}</p>}
                                <p className="mt-1">
                                    {selected.allowPayLater
                                        ? selected.creditLimit !== null
                                            ? t('customers.limitOf', { amount: formatMoney(selected.creditLimit) })
                                            : t('customers.payLaterNoLimit')
                                        : t('customers.noPayLater')}
                                </p>
                            </div>
                            <div className="text-right">
                                <p className={`text-2xl font-bold ${selected.balance > 0 ? 'text-red-400' : 'text-text-primary'}`}>
                                    {formatMoney(selected.balance)}
                                </p>
                                <p className="text-xs text-text-secondary">{t('customers.balance')}</p>
                            </div>
                        </div>

                        <div className="flex flex-wrap gap-2">
                            <button type="button" className={primaryButton} onClick={() => setPaying(true)} disabled={!selected.isActive && selected.balance <= 0}>
                                <Wallet size={16} /> {t('customers.payment.take')}
                            </button>
                            <button type="button" className={secondaryButton} onClick={() => setEditing(selected)}>
                                {t('common.edit')}
                            </button>
                            <button type="button" className={secondaryButton} onClick={() => void toggleActive(selected)}>
                                {selected.isActive ? t('common.deactivate') : t('common.activate')}
                            </button>
                        </div>

                        <div className="flex gap-1 border-b border-white/10">
                            {(['statement', 'prices', 'regular'] as const).map((key) => (
                                <button
                                    key={key}
                                    type="button"
                                    onClick={() => setTab(key)}
                                    className={`-mb-px border-b-2 px-4 py-2 text-sm font-medium transition ${
                                        tab === key ? 'border-brand-yellow text-brand-yellow' : 'border-transparent text-text-secondary hover:text-text-primary'
                                    }`}
                                >
                                    {t(`customers.tabs.${key}`)}
                                    {key === 'prices' && selected.prices.length > 0 && ` (${selected.prices.length})`}
                                    {key === 'regular' && selected.regularOrders.length > 0 && ` (${selected.regularOrders.length})`}
                                </button>
                            ))}
                        </div>

                        {tab === 'statement' && (
                            <CustomerStatement
                                customerId={selected.id}
                                canCancelPayments
                                version={statementVersion}
                                onChanged={() => {
                                    setStatementVersion((version) => version + 1)
                                    void refreshSelected()
                                }}
                            />
                        )}
                        {tab === 'prices' && (
                            <CustomerPricesEditor
                                key={selected.id + selected.prices.length}
                                customerId={selected.id}
                                prices={selected.prices}
                                products={products.filter((product) => !product.isCombo || selected.prices.some((price) => price.productId === product.id))}
                                onSaved={() => void refreshSelected()}
                            />
                        )}
                        {tab === 'regular' && (
                            <RegularOrdersEditor
                                customerId={selected.id}
                                orders={selected.regularOrders}
                                products={products}
                                onChanged={() => void refreshSelected()}
                            />
                        )}
                    </div>
                </Modal>
            )}

            {editing && (
                <CustomerFormDialog
                    customer={editing === 'new' ? null : editing}
                    canManageAccount
                    onClose={() => setEditing(null)}
                    onSaved={(saved) => {
                        setEditing(null)
                        setReloadCount((count) => count + 1)
                        void openCustomer(saved.id, editing === 'new' ? 'prices' : undefined)
                    }}
                />
            )}

            {paying && selected && (
                <CustomerPaymentDialog
                    customer={selected}
                    onClose={() => setPaying(false)}
                    onSaved={() => {
                        setPaying(false)
                        setStatementVersion((version) => version + 1)
                        void refreshSelected()
                    }}
                />
            )}
        </div>
    )
}
