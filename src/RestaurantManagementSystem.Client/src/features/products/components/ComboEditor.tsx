import { useEffect, useMemo, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { AlertCircle, Loader2, Plus, Trash2, X } from 'lucide-react'

import productApi from '../../../services/api/productApi'
import { fetchAllPages } from '../../../services/api/pagination'
import { getApiErrorMessage } from '../../../utils/apiError'
import { isValidQuantity, unitLabel } from '../../../utils/units'
import type { ProductDto, ProductListDto, UpdateComboRequest } from '../types/product.types'

interface ItemRow {
    productId: string
    quantity: string
}

interface ChoiceRow extends ItemRow {
    extraPrice: string
}

interface GroupRow {
    name: string
    minChoices: string
    maxChoices: string
    choices: ChoiceRow[]
}

interface ComboEditorProps {
    product: ProductListDto
    formatCurrency: (value: number) => string
    onClose: () => void
    onSaved: () => void
}

const inputClass =
    'w-full rounded-lg border border-white/10 bg-background px-3 py-2 text-sm text-text-primary outline-none focus:border-brand-yellow/60'

/**
 * Sets what a combo holds: items always included (burger, fries) and choice groups the cashier
 * fills in (drink: pick 1, an upgrade may cost extra). The combo keeps its own price.
 */
export default function ComboEditor({ product, formatCurrency, onClose, onSaved }: ComboEditorProps) {
    const { t } = useTranslation()

    const [menu, setMenu] = useState<ProductListDto[]>([])
    const [details, setDetails] = useState<ProductDto | null>(null)
    const [items, setItems] = useState<ItemRow[]>([])
    const [groups, setGroups] = useState<GroupRow[]>([])
    const [loading, setLoading] = useState(true)
    const [saving, setSaving] = useState(false)
    const [error, setError] = useState<string | null>(null)

    useEffect(() => {
        let cancelled = false

        Promise.all([
            fetchAllPages((page) => productApi.getProducts({ page, isActive: true })),
            productApi.getProductById(product.id),
        ])
            .then(([all, loaded]) => {
                if (cancelled) return
                // A combo cannot hold itself or another combo.
                setMenu(all.filter((x) => x.id !== product.id && !x.isCombo))
                setDetails(loaded)
                setItems(
                    (loaded.combo?.items ?? []).map((x) => ({
                        productId: x.productId,
                        quantity: String(x.quantity),
                    })),
                )
                setGroups(
                    (loaded.combo?.groups ?? []).map((g) => ({
                        name: g.name,
                        minChoices: String(g.minChoices),
                        maxChoices: String(g.maxChoices),
                        choices: g.choices.map((c) => ({
                            productId: c.productId,
                            quantity: String(c.quantity),
                            extraPrice: String(c.extraPrice),
                        })),
                    })),
                )
            })
            .catch((err) => !cancelled && setError(getApiErrorMessage(err, t('combo.loadError'))))
            .finally(() => !cancelled && setLoading(false))

        return () => {
            cancelled = true
        }
    }, [product.id, t])

    const productsById = useMemo(() => new Map(menu.map((x) => [x.id, x])), [menu])
    const num = (value: string) => Number(value.replace(',', '.'))

    const problem = useMemo(() => {
        const rows = [...items, ...groups.flatMap((g) => g.choices)]
        if (rows.some((r) => !r.productId)) return t('combo.errors.pickProduct')
        if (rows.some((r) => !isValidQuantity(num(r.quantity), productsById.get(r.productId)?.unit)))
            return t('combo.errors.quantity')
        for (const group of groups) {
            const min = num(group.minChoices)
            const max = num(group.maxChoices)
            if (!group.name.trim()) return t('combo.errors.groupName')
            if (group.choices.length === 0) return t('combo.errors.noChoices', { name: group.name })
            if (!Number.isInteger(min) || !Number.isInteger(max) || min < 0 || max < 1 || min > max || max > group.choices.length)
                return t('combo.errors.limits', { name: group.name })
            if (group.choices.some((c) => !(num(c.extraPrice) >= 0))) return t('combo.errors.extraPrice')
        }
        return null
    }, [items, groups, productsById, t])

    const save = async (clear = false) => {
        if (!clear && problem) {
            setError(problem)
            return
        }

        const request: UpdateComboRequest = clear
            ? { items: [], groups: [] }
            : {
                  items: items.map((x) => ({ productId: x.productId, quantity: num(x.quantity) })),
                  groups: groups.map((g) => ({
                      name: g.name.trim(),
                      minChoices: num(g.minChoices),
                      maxChoices: num(g.maxChoices),
                      choices: g.choices.map((c) => ({
                          productId: c.productId,
                          quantity: num(c.quantity),
                          extraPrice: num(c.extraPrice),
                      })),
                  })),
              }

        setSaving(true)
        setError(null)

        try {
            await productApi.updateCombo(product.id, request)
            onSaved()
        } catch (err) {
            setError(getApiErrorMessage(err, t('combo.saveError')))
        } finally {
            setSaving(false)
        }
    }

    const updateGroup = (index: number, change: Partial<GroupRow>) =>
        setGroups((current) => current.map((g, i) => (i === index ? { ...g, ...change } : g)))

    const productSelect = (value: string, onChange: (id: string) => void) => (
        <select value={value} onChange={(e) => onChange(e.target.value)} className={inputClass}>
            <option value="">{t('combo.chooseProduct')}</option>
            {menu.map((x) => (
                <option key={x.id} value={x.id}>
                    {x.name} · {x.categoryName}
                </option>
            ))}
        </select>
    )

    const unitOf = (productId: string) => unitLabel(productsById.get(productId)?.unit)
    const isCombo = items.length > 0 || groups.length > 0

    return (
        <div
            className="fixed inset-0 z-50 flex items-center justify-center overflow-y-auto bg-black/70 p-4"
            onMouseDown={(e) => e.target === e.currentTarget && !saving && onClose()}
        >
            <div role="dialog" aria-modal="true" className="w-full max-w-3xl rounded-2xl border border-white/10 bg-card p-6 shadow-2xl">
                <div className="flex items-start justify-between gap-4">
                    <div>
                        <h2 className="text-xl font-bold text-text-primary">
                            {t('combo.title', { name: product.name })}
                        </h2>
                        <p className="mt-1 text-sm text-text-secondary">
                            {t('combo.subtitle', { price: formatCurrency(product.price) })}
                        </p>
                    </div>
                    <button type="button" onClick={onClose} disabled={saving} className="rounded-lg p-2 text-text-secondary hover:bg-white/5">
                        <X size={18} />
                    </button>
                </div>

                {loading ? (
                    <div className="flex justify-center py-12 text-text-secondary">
                        <Loader2 className="animate-spin" />
                    </div>
                ) : (
                    <div className="mt-5 space-y-6">
                        {(product.unit ?? 0) !== 0 && (
                            <p className="rounded-lg bg-red-500/10 px-3 py-2 text-sm text-red-400">{t('combo.pieceOnly')}</p>
                        )}

                        {/* Always included */}
                        <section>
                            <div className="mb-2 flex items-center justify-between">
                                <div>
                                    <h3 className="font-semibold text-text-primary">{t('combo.fixedTitle')}</h3>
                                    <p className="text-xs text-text-secondary">{t('combo.fixedHint')}</p>
                                </div>
                                <button
                                    type="button"
                                    onClick={() => setItems((c) => [...c, { productId: '', quantity: '1' }])}
                                    className="inline-flex items-center gap-1 rounded-lg border border-white/10 px-3 py-1.5 text-sm text-text-primary hover:bg-white/5"
                                >
                                    <Plus size={14} /> {t('combo.addItem')}
                                </button>
                            </div>
                            <div className="space-y-2">
                                {items.map((item, index) => (
                                    <div key={index} className="grid grid-cols-[1fr_7rem_auto] items-center gap-2">
                                        {productSelect(item.productId, (id) =>
                                            setItems((c) => c.map((x, i) => (i === index ? { ...x, productId: id } : x))),
                                        )}
                                        <div className="flex items-center gap-1">
                                            <input
                                                inputMode="decimal"
                                                aria-label={t('combo.quantity')}
                                                value={item.quantity}
                                                onChange={(e) =>
                                                    setItems((c) => c.map((x, i) => (i === index ? { ...x, quantity: e.target.value } : x)))
                                                }
                                                className={inputClass}
                                            />
                                            <span className="text-xs text-text-secondary">{unitOf(item.productId)}</span>
                                        </div>
                                        <button
                                            type="button"
                                            title={t('combo.remove')}
                                            onClick={() => setItems((c) => c.filter((_, i) => i !== index))}
                                            className="rounded-lg p-2 text-red-400 hover:bg-red-500/10"
                                        >
                                            <Trash2 size={16} />
                                        </button>
                                    </div>
                                ))}
                            </div>
                        </section>

                        {/* Choices */}
                        <section>
                            <div className="mb-2 flex items-center justify-between">
                                <div>
                                    <h3 className="font-semibold text-text-primary">{t('combo.groupsTitle')}</h3>
                                    <p className="text-xs text-text-secondary">{t('combo.groupsHint')}</p>
                                </div>
                                <button
                                    type="button"
                                    onClick={() =>
                                        setGroups((c) => [
                                            ...c,
                                            { name: '', minChoices: '1', maxChoices: '1', choices: [{ productId: '', quantity: '1', extraPrice: '0' }] },
                                        ])
                                    }
                                    className="inline-flex items-center gap-1 rounded-lg border border-white/10 px-3 py-1.5 text-sm text-text-primary hover:bg-white/5"
                                >
                                    <Plus size={14} /> {t('combo.addGroup')}
                                </button>
                            </div>

                            <div className="space-y-4">
                                {groups.map((group, gi) => (
                                    <div key={gi} className="rounded-xl border border-white/10 p-3">
                                        <div className="grid grid-cols-[1fr_6rem_6rem_auto] items-end gap-2">
                                            <label className="text-xs text-text-secondary">
                                                {t('combo.groupName')}
                                                <input
                                                    value={group.name}
                                                    maxLength={100}
                                                    placeholder={t('combo.groupNamePlaceholder')}
                                                    onChange={(e) => updateGroup(gi, { name: e.target.value })}
                                                    className={inputClass}
                                                />
                                            </label>
                                            <label className="text-xs text-text-secondary">
                                                {t('combo.min')}
                                                <input
                                                    inputMode="numeric"
                                                    value={group.minChoices}
                                                    onChange={(e) => updateGroup(gi, { minChoices: e.target.value })}
                                                    className={inputClass}
                                                />
                                            </label>
                                            <label className="text-xs text-text-secondary">
                                                {t('combo.max')}
                                                <input
                                                    inputMode="numeric"
                                                    value={group.maxChoices}
                                                    onChange={(e) => updateGroup(gi, { maxChoices: e.target.value })}
                                                    className={inputClass}
                                                />
                                            </label>
                                            <button
                                                type="button"
                                                title={t('combo.remove')}
                                                onClick={() => setGroups((c) => c.filter((_, i) => i !== gi))}
                                                className="rounded-lg p-2 text-red-400 hover:bg-red-500/10"
                                            >
                                                <Trash2 size={16} />
                                            </button>
                                        </div>

                                        <div className="mt-3 space-y-2">
                                            <div className="grid grid-cols-[1fr_7rem_7rem_auto] gap-2 text-xs text-text-secondary">
                                                <span>{t('combo.choice')}</span>
                                                <span>{t('combo.quantity')}</span>
                                                <span>{t('combo.extraPrice')}</span>
                                                <span className="w-8" />
                                            </div>
                                            {group.choices.map((choice, ci) => {
                                                const setChoice = (change: Partial<ChoiceRow>) =>
                                                    updateGroup(gi, {
                                                        choices: group.choices.map((c, i) => (i === ci ? { ...c, ...change } : c)),
                                                    })
                                                return (
                                                    <div key={ci} className="grid grid-cols-[1fr_7rem_7rem_auto] items-center gap-2">
                                                        {productSelect(choice.productId, (id) => setChoice({ productId: id }))}
                                                        <div className="flex items-center gap-1">
                                                            <input
                                                                inputMode="decimal"
                                                                aria-label={t('combo.quantity')}
                                                                value={choice.quantity}
                                                                onChange={(e) => setChoice({ quantity: e.target.value })}
                                                                className={inputClass}
                                                            />
                                                            <span className="text-xs text-text-secondary">{unitOf(choice.productId)}</span>
                                                        </div>
                                                        <input
                                                            inputMode="decimal"
                                                            aria-label={t('combo.extraPrice')}
                                                            value={choice.extraPrice}
                                                            onChange={(e) => setChoice({ extraPrice: e.target.value })}
                                                            className={inputClass}
                                                        />
                                                        <button
                                                            type="button"
                                                            title={t('combo.remove')}
                                                            onClick={() =>
                                                                updateGroup(gi, { choices: group.choices.filter((_, i) => i !== ci) })
                                                            }
                                                            className="rounded-lg p-2 text-red-400 hover:bg-red-500/10"
                                                        >
                                                            <Trash2 size={16} />
                                                        </button>
                                                    </div>
                                                )
                                            })}
                                            <button
                                                type="button"
                                                onClick={() =>
                                                    updateGroup(gi, {
                                                        choices: [...group.choices, { productId: '', quantity: '1', extraPrice: '0' }],
                                                    })
                                                }
                                                className="inline-flex items-center gap-1 text-sm text-brand-yellow hover:underline"
                                            >
                                                <Plus size={14} /> {t('combo.addChoice')}
                                            </button>
                                        </div>
                                    </div>
                                ))}
                            </div>
                        </section>

                        {details?.combo && (
                            <p className="text-sm text-text-secondary">
                                {t('combo.baseCost', { cost: formatCurrency(details.combo.baseCost) })}
                            </p>
                        )}

                        {error && (
                            <div className="flex items-start gap-2 rounded-lg border border-red-500/30 bg-red-500/10 px-3 py-2 text-sm text-red-400">
                                <AlertCircle size={16} className="mt-0.5 shrink-0" />
                                {error}
                            </div>
                        )}

                        <div className="flex flex-wrap items-center justify-between gap-2 border-t border-white/10 pt-4">
                            {details?.isCombo ? (
                                <button
                                    type="button"
                                    disabled={saving}
                                    onClick={() => save(true)}
                                    className="rounded-lg border border-red-500/30 px-4 py-2 text-sm text-red-400 hover:bg-red-500/10 disabled:opacity-40"
                                >
                                    {t('combo.clear')}
                                </button>
                            ) : (
                                <span />
                            )}
                            <div className="flex gap-2">
                                <button
                                    type="button"
                                    onClick={onClose}
                                    disabled={saving}
                                    className="rounded-lg border border-white/10 px-4 py-2 text-sm text-text-primary hover:bg-white/5"
                                >
                                    {t('common.cancel')}
                                </button>
                                <button
                                    type="button"
                                    disabled={saving || !isCombo}
                                    onClick={() => save()}
                                    className="inline-flex items-center gap-2 rounded-lg bg-brand-yellow px-4 py-2 text-sm font-semibold text-black disabled:opacity-40"
                                >
                                    {saving && <Loader2 size={16} className="animate-spin" />}
                                    {t('combo.save')}
                                </button>
                            </div>
                        </div>
                    </div>
                )}
            </div>
        </div>
    )
}
