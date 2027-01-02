import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Pencil, Plus, Trash2 } from 'lucide-react'

import customerApi from '../../../services/api/customerApi'
import { getApiErrorMessage } from '../../../utils/apiError'
import { formatQuantity, isValidQuantity, unitLabel } from '../../../utils/units'
import type { ProductListDto } from '../../products/types/product.types'
import { ALL_DAYS, type RegularOrderDto } from '../types/customer.types'
import Modal from './Modal'
import { inputClass, parseAmount, primaryButton, secondaryButton } from './format'

const DAY_KEYS = ['mon', 'tue', 'wed', 'thu', 'fri', 'sat', 'sun'] as const

interface RegularOrdersEditorProps {
    customerId: string
    orders: RegularOrderDto[]
    products: ProductListDto[]
    onChanged: () => void
}

function useDayNames() {
    const { t } = useTranslation()
    return (days: number) =>
        days === ALL_DAYS
            ? t('customers.regular.everyDay')
            : DAY_KEYS.filter((_, index) => (days & (1 << index)) !== 0)
                .map((key) => t(`customers.regular.days.${key}`))
                .join(', ')
}

/** Orders the customer places again and again; the till lists the ones due today. */
export default function RegularOrdersEditor({ customerId, orders, products, onChanged }: RegularOrdersEditorProps) {
    const { t } = useTranslation()
    const dayNames = useDayNames()
    const [editing, setEditing] = useState<RegularOrderDto | 'new' | null>(null)
    const [error, setError] = useState<string | null>(null)

    const toggleActive = async (order: RegularOrderDto) => {
        try {
            setError(null)
            await customerApi.setRegularOrderActive(order.id, !order.isActive)
            onChanged()
        } catch (toggleError) {
            setError(getApiErrorMessage(toggleError, t('customers.errors.saveFailed')))
        }
    }

    return (
        <div className="space-y-3">
            <p className="text-sm text-text-secondary">{t('customers.regular.hint')}</p>

            {orders.length === 0 && (
                <p className="rounded-xl border border-dashed border-white/10 p-4 text-center text-sm text-text-secondary">
                    {t('customers.regular.empty')}
                </p>
            )}

            {orders.map((order) => (
                <div key={order.id} className={`rounded-xl border border-white/10 p-3 ${order.isActive ? '' : 'opacity-60'}`}>
                    <div className="flex flex-wrap items-center justify-between gap-2">
                        <div>
                            <p className="font-semibold">{order.name}</p>
                            <p className="text-xs text-text-secondary">
                                {dayNames(order.daysOfWeek)} · {t(`customers.regular.types.${order.orderType}`)}
                                {!order.isActive && ` · ${t('common.inactive')}`}
                            </p>
                        </div>
                        <div className="flex gap-2">
                            <button type="button" className={secondaryButton} onClick={() => setEditing(order)}>
                                <Pencil size={15} /> {t('common.edit')}
                            </button>
                            <button type="button" className={secondaryButton} onClick={() => void toggleActive(order)}>
                                {order.isActive ? t('common.deactivate') : t('common.activate')}
                            </button>
                        </div>
                    </div>
                    <p className="mt-2 text-sm">
                        {order.items.map((item) => `${formatQuantity(item.quantity, item.unit)} ${item.productName}`).join(', ')}
                    </p>
                    {order.note && <p className="mt-1 text-xs text-text-secondary">{order.note}</p>}
                </div>
            ))}

            <button type="button" className={primaryButton} onClick={() => setEditing('new')}>
                <Plus size={16} /> {t('customers.regular.add')}
            </button>

            {error && <p className="text-sm text-red-500">{error}</p>}

            {editing && (
                <RegularOrderDialog
                    customerId={customerId}
                    order={editing === 'new' ? null : editing}
                    products={products.filter((product) => !product.isCombo)}
                    onClose={() => setEditing(null)}
                    onSaved={() => {
                        setEditing(null)
                        onChanged()
                    }}
                />
            )}
        </div>
    )
}

interface DialogProps {
    customerId: string
    order: RegularOrderDto | null
    products: ProductListDto[]
    onClose: () => void
    onSaved: () => void
}

function RegularOrderDialog({ customerId, order, products, onClose, onSaved }: DialogProps) {
    const { t } = useTranslation()
    const [name, setName] = useState(order?.name ?? t('customers.regular.defaultName'))
    const [days, setDays] = useState(order?.daysOfWeek ?? ALL_DAYS)
    const [orderType, setOrderType] = useState(order?.orderType ?? 2)
    const [note, setNote] = useState(order?.note ?? '')
    const [items, setItems] = useState(() => (order?.items ?? []).map((item) => ({
        productId: item.productId,
        name: item.productName,
        unit: item.unit,
        quantity: item.quantity.toString(),
    })))
    const [adding, setAdding] = useState('')
    const [isSaving, setIsSaving] = useState(false)
    const [error, setError] = useState<string | null>(null)

    const save = async () => {
        const lines = items.map((item) => ({ ...item, value: parseAmount(item.quantity) }))
        if (!name.trim()) return setError(t('customers.errors.nameRequired'))
        if (days === 0) return setError(t('customers.errors.noDays'))
        if (lines.length === 0) return setError(t('customers.errors.noItems'))
        const bad = lines.find((line) => !isValidQuantity(line.value, line.unit))
        if (bad) return setError(t('customers.errors.invalidQuantity', { name: bad.name }))

        const request = {
            name: name.trim(),
            daysOfWeek: days,
            orderType,
            note: note.trim() || null,
            items: lines.map((line) => ({ productId: line.productId, quantity: line.value })),
        }

        try {
            setIsSaving(true)
            setError(null)
            if (order) await customerApi.updateRegularOrder(order.id, request)
            else await customerApi.createRegularOrder(customerId, request)
            onSaved()
        } catch (saveError) {
            setError(getApiErrorMessage(saveError, t('customers.errors.saveFailed')))
        } finally {
            setIsSaving(false)
        }
    }

    return (
        <Modal title={order ? t('customers.regular.edit') : t('customers.regular.add')} onClose={onClose}>
            <div className="space-y-3">
                <label className="block text-sm">
                    {t('customers.regular.name')}
                    <input className={`${inputClass} mt-1`} value={name} maxLength={100}
                        onChange={(event) => setName(event.target.value)} />
                </label>

                <div>
                    <p className="mb-1 text-sm">{t('customers.regular.daysLabel')}</p>
                    <div className="flex flex-wrap gap-1.5">
                        {DAY_KEYS.map((key, index) => {
                            const bit = 1 << index
                            const on = (days & bit) !== 0
                            return (
                                <button
                                    key={key}
                                    type="button"
                                    aria-pressed={on}
                                    onClick={() => setDays(days ^ bit)}
                                    className={`rounded-lg border px-3 py-1.5 text-sm transition ${
                                        on ? 'border-brand-yellow bg-brand-yellow/15 text-brand-yellow' : 'border-white/10 hover:bg-white/5'
                                    }`}
                                >
                                    {t(`customers.regular.days.${key}`)}
                                </button>
                            )
                        })}
                    </div>
                </div>

                <label className="block text-sm">
                    {t('customers.regular.orderType')}
                    <select className={`${inputClass} mt-1`} value={orderType}
                        onChange={(event) => setOrderType(Number(event.target.value))}>
                        {[2, 1, 0].map((type) => (
                            <option key={type} value={type}>{t(`customers.regular.types.${type}`)}</option>
                        ))}
                    </select>
                </label>

                <div>
                    <p className="mb-1 text-sm">{t('customers.regular.items')}</p>
                    <ul className="space-y-2">
                        {items.map((item) => (
                            <li key={item.productId} className="flex items-center gap-2 text-sm">
                                <span className="flex-1">{item.name}</span>
                                <input
                                    className={`${inputClass} w-24`}
                                    value={item.quantity}
                                    inputMode="decimal"
                                    aria-label={t('customers.regular.quantityOf', { name: item.name })}
                                    onChange={(event) => setItems((current) => current.map((line) =>
                                        line.productId === item.productId ? { ...line, quantity: event.target.value } : line))}
                                />
                                <span className="w-10 text-text-secondary">{unitLabel(item.unit)}</span>
                                <button
                                    type="button"
                                    aria-label={t('common.delete')}
                                    onClick={() => setItems((current) => current.filter((line) => line.productId !== item.productId))}
                                    className="rounded-lg p-2 text-red-400 transition hover:bg-red-500/10"
                                >
                                    <Trash2 size={15} />
                                </button>
                            </li>
                        ))}
                    </ul>
                    <select
                        className={`${inputClass} mt-2`}
                        value={adding}
                        aria-label={t('customers.regular.addItem')}
                        onChange={(event) => {
                            const product = products.find((item) => item.id === event.target.value)
                            if (product) {
                                setItems((current) => [...current, {
                                    productId: product.id, name: product.name, unit: product.unit, quantity: '1',
                                }])
                            }
                            setAdding('')
                        }}
                    >
                        <option value="">{t('customers.regular.addItem')}</option>
                        {products.filter((product) => !items.some((item) => item.productId === product.id)).map((product) => (
                            <option key={product.id} value={product.id}>{product.name}</option>
                        ))}
                    </select>
                </div>

                <label className="block text-sm">
                    {t('customers.regular.note')}
                    <input className={`${inputClass} mt-1`} value={note} maxLength={200}
                        onChange={(event) => setNote(event.target.value)} />
                </label>

                {error && <p className="text-sm text-red-500">{error}</p>}

                <div className="flex justify-end gap-2 pt-2">
                    <button type="button" className={secondaryButton} onClick={onClose}>{t('common.cancel')}</button>
                    <button type="button" className={primaryButton} disabled={isSaving} onClick={() => void save()}>
                        {isSaving ? t('common.saving') : t('common.save')}
                    </button>
                </div>
            </div>
        </Modal>
    )
}
