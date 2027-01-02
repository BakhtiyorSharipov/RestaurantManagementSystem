import { useMemo, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Trash2 } from 'lucide-react'

import customerApi from '../../../services/api/customerApi'
import { getApiErrorMessage } from '../../../utils/apiError'
import { unitLabel } from '../../../utils/units'
import type { ProductListDto } from '../../products/types/product.types'
import type { CustomerPriceDto } from '../types/customer.types'
import { formatMoney, inputClass, parseAmount, primaryButton } from './format'

interface CustomerPricesEditorProps {
    customerId: string
    prices: CustomerPriceDto[]
    products: ProductListDto[]
    onSaved: () => void
}

interface Row {
    productId: string
    name: string
    unit: number
    menuPrice: number
    price: string
}

/** The customer's own prices; products without one use the menu price. */
export default function CustomerPricesEditor({ customerId, prices, products, onSaved }: CustomerPricesEditorProps) {
    const { t } = useTranslation()
    const [rows, setRows] = useState<Row[]>(() => prices.map((price) => ({
        productId: price.productId,
        name: price.productName,
        unit: price.unit,
        menuPrice: price.menuPrice,
        price: price.price.toString(),
    })))
    const [adding, setAdding] = useState('')
    const [isSaving, setIsSaving] = useState(false)
    const [message, setMessage] = useState<{ error: boolean; text: string } | null>(null)

    const available = useMemo(
        () => products.filter((product) => !rows.some((row) => row.productId === product.id)),
        [products, rows],
    )

    const add = (productId: string) => {
        const product = products.find((item) => item.id === productId)
        if (!product) return
        setRows((current) => [...current, {
            productId: product.id,
            name: product.name,
            unit: product.unit,
            menuPrice: product.price,
            price: product.price.toString(),
        }])
        setAdding('')
    }

    const save = async () => {
        const parsed = rows.map((row) => ({ productId: row.productId, price: parseAmount(row.price) }))
        if (parsed.some((row) => !Number.isFinite(row.price) || row.price <= 0)) {
            setMessage({ error: true, text: t('customers.errors.invalidPrice') })
            return
        }

        try {
            setIsSaving(true)
            setMessage(null)
            await customerApi.updatePrices(customerId, parsed.map((row) => ({
                productId: row.productId,
                price: Math.round(row.price * 100) / 100,
            })))
            setMessage({ error: false, text: t('customers.prices.saved') })
            onSaved()
        } catch (saveError) {
            setMessage({ error: true, text: getApiErrorMessage(saveError, t('customers.errors.saveFailed')) })
        } finally {
            setIsSaving(false)
        }
    }

    return (
        <div className="space-y-3">
            <p className="text-sm text-text-secondary">{t('customers.prices.hint')}</p>

            {rows.length === 0 ? (
                <p className="rounded-xl border border-dashed border-white/10 p-4 text-center text-sm text-text-secondary">
                    {t('customers.prices.empty')}
                </p>
            ) : (
                <ul className="divide-y divide-white/10 rounded-xl border border-white/10">
                    {rows.map((row) => (
                        <li key={row.productId} className="flex flex-wrap items-center gap-3 px-3 py-2 text-sm">
                            <span className="min-w-40 flex-1">
                                {row.name}
                                <span className="block text-xs text-text-secondary">
                                    {t('customers.prices.menuPrice')}: {formatMoney(row.menuPrice)} / {unitLabel(row.unit)}
                                </span>
                            </span>
                            <input
                                className={`${inputClass} w-32`}
                                value={row.price}
                                inputMode="decimal"
                                aria-label={t('customers.prices.price', { name: row.name })}
                                onChange={(event) => setRows((current) => current.map((item) =>
                                    item.productId === row.productId ? { ...item, price: event.target.value } : item))}
                            />
                            <button
                                type="button"
                                aria-label={t('common.delete')}
                                onClick={() => setRows((current) => current.filter((item) => item.productId !== row.productId))}
                                className="rounded-lg p-2 text-red-400 transition hover:bg-red-500/10"
                            >
                                <Trash2 size={16} />
                            </button>
                        </li>
                    ))}
                </ul>
            )}

            <div className="flex flex-wrap items-center gap-2">
                <select
                    className={`${inputClass} flex-1`}
                    value={adding}
                    aria-label={t('customers.prices.add')}
                    onChange={(event) => add(event.target.value)}
                >
                    <option value="">{t('customers.prices.add')}</option>
                    {available.map((product) => (
                        <option key={product.id} value={product.id}>
                            {product.name} ({formatMoney(product.price)})
                        </option>
                    ))}
                </select>
                <button type="button" className={primaryButton} disabled={isSaving} onClick={() => void save()}>
                    {isSaving ? t('common.saving') : t('customers.prices.save')}
                </button>
            </div>

            {message && (
                <p className={`text-sm ${message.error ? 'text-red-500' : 'text-green-500'}`}>{message.text}</p>
            )}
        </div>
    )
}
