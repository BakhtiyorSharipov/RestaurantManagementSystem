
import { useState } from 'react'
import { MessageSquare, Minus, Plus, ShoppingCart, Trash2 } from 'lucide-react'
import { useTranslation } from 'react-i18next'

import type { CartItem } from '../types/cart.types'
import { formatComboPart, formatQuantity, isWholeUnit } from '../../../utils/units'

interface OrderCartProps {
    items: CartItem[]
    onIncrease: (cartItemId: string) => void
    onDecrease: (cartItemId: string) => void
    onRemove: (cartItemId: string) => void
    onCustomize: (cartItemId: string) => void
    onNoteChange: (cartItemId: string, note: string) => void
    /** Opens the amount picker for a line (weight and bulk products). */
    onEditQuantity: (cartItemId: string) => void
    formatCurrency: (amount: number) => string
    onClear: () => void
    onContinue: () => void
    isSubmitting: boolean
    /** Replaces "Continue to payment", e.g. "Update order #12" while an unpaid order is on screen. */
    continueLabel?: string
    /** False when there is nothing new to send (the order on screen already matches the cart). */
    canContinue?: boolean
}

function OrderCart({
                       items,
                       onIncrease,
                       onDecrease,
                       onRemove,
                       onCustomize,
                       onNoteChange,
                       onEditQuantity,
                       formatCurrency,
                       onClear,
                       onContinue,
                       isSubmitting,
                       continueLabel,
                       canContinue = true,
                   }: OrderCartProps) {
    const { t } = useTranslation()
    // Lines whose note field is open (a line with a note always shows it).
    const [openNotes, setOpenNotes] = useState<string[]>([])

    // Lines, not kilograms: "3 items" for 2 burgers and 5.5 kg of strips would be misleading.
    const totalQuantity = items.reduce(
        (total, item) => total + (isWholeUnit(item.unit) ? item.quantity : 1),
        0,
    )

    // Each line is rounded to the cent, as the server does (5.5 kg × 12.99).
    const lineTotal = (item: CartItem) => Math.round(item.price * item.quantity * 100) / 100

    const totalAmount = items.reduce((total, item) => total + lineTotal(item), 0)

    const formatPrice = formatCurrency

    return (
        <div className="min-w-0 rounded-2xl bg-surface p-4">
            {/* Cart header */}
            <div className="flex items-center justify-between border-b border-white/10 pb-3">
                <div>
                    <h2 className="text-lg font-bold">
                        {t('cashier.currentOrder')}
                    </h2>

                    <p className="text-sm text-text-secondary">
                        {t('cashier.itemsCount', { count: totalQuantity })}
                    </p>
                </div>

                <ShoppingCart className="text-brand-yellow" size={24} />
            </div>

            {/* Cart items */}
            <div className="min-w-0 pt-3 pb-3">
                {items.length === 0 ? (
                    <div className="flex min-h-40 flex-col items-center justify-center text-center">
                        <ShoppingCart
                            size={40}
                            className="mb-3 text-text-secondary"
                        />

                        <p className="font-medium">
                            {t('cashier.emptyCart')}
                        </p>

                        <p className="mt-1 text-sm text-text-secondary">
                            {t('cashier.emptyCartDescription')}
                        </p>
                    </div>
                ) : (
                    <div className="space-y-3">
                        {items.map((item) => (
                            <div
                                key={item.id}
                                className="rounded-xl bg-surface-light p-3"
                            >
                                {/* Product header */}
                                <div className="flex items-start justify-between gap-2">
                                    <div className="min-w-0">
                                        <h3 className="break-words font-semibold">
                                            {item.name}
                                        </h3>

                                        <p className="mt-1 text-sm text-text-secondary">
                                            {formatPrice(item.price)}
                                        </p>
                                    </div>

                                    <button
                                        type="button"
                                        onClick={() => onRemove(item.id)}
                                        disabled={isSubmitting}
                                        className="flex h-11 w-11 shrink-0 items-center justify-center rounded-lg text-text-secondary transition hover:bg-red-500/10 hover:text-red-500 disabled:opacity-50"
                                        aria-label={t('cashier.removeItem', {
                                            name: item.name,
                                        })}
                                    >
                                        <Trash2 size={16} />
                                    </button>
                                </div>

                                {/* What the combo holds, with upgrades */}
                                {item.comboParts?.length > 0 && (
                                    <div className="mt-2 space-y-1 border-l-2 border-brand-yellow/40 pl-2">
                                        {item.comboParts.map((part, partIndex) => (
                                            <div
                                                key={`${part.choiceId ?? part.name}-${partIndex}`}
                                                className="flex justify-between gap-2 text-xs text-text-secondary"
                                            >
                                                <span className="min-w-0 break-words">
                                                    {part.groupName ? `${part.groupName}: ` : ''}
                                                    {formatComboPart(part.name, part.quantity, part.unit)}
                                                </span>
                                                {part.extraPrice > 0 && (
                                                    <span className="shrink-0">+{formatPrice(part.extraPrice)}</span>
                                                )}
                                            </div>
                                        ))}
                                    </div>
                                )}

                                {/* Selected options */}
                                {item.options.length > 0 && (
                                    <div className="mt-2 space-y-1">
                                        {item.options.map((option) => (
                                            <div
                                                key={option.productOptionId}
                                                className="flex justify-between gap-2 text-xs text-text-secondary"
                                            >
                                                <span className="min-w-0 break-words">
                                                    {option.type === 1 ? '−' : '+'}{' '}
                                                    {option.name}
                                                </span>

                                                {option.additionalPrice > 0 && (
                                                    <span className="shrink-0">
                                                        +{formatPrice(option.additionalPrice)}
                                                    </span>
                                                )}
                                            </div>
                                        ))}
                                    </div>
                                )}

                                {/* Customize and note */}
                                <div className="mt-2 flex flex-wrap gap-x-4 gap-y-1">
                                    {item.availableOptions.length > 0 && (
                                        <button
                                            type="button"
                                            onClick={() => onCustomize(item.id)}
                                            disabled={isSubmitting}
                                            className="min-h-9 text-sm font-semibold text-brand-yellow transition hover:underline disabled:opacity-50"
                                        >
                                            {t('cashier.customize')}
                                        </button>
                                    )}

                                    {!item.note && !openNotes.includes(item.id) && (
                                        <button
                                            type="button"
                                            onClick={() => setOpenNotes((ids) => [...ids, item.id])}
                                            disabled={isSubmitting}
                                            className="flex min-h-9 items-center gap-1 text-sm font-semibold text-text-secondary transition hover:text-brand-yellow disabled:opacity-50"
                                        >
                                            <MessageSquare size={14} />
                                            {t('cashier.addNote')}
                                        </button>
                                    )}
                                </div>

                                {(item.note || openNotes.includes(item.id)) && (
                                    <input
                                        type="text"
                                        value={item.note}
                                        onChange={(event) => onNoteChange(item.id, event.target.value)}
                                        maxLength={200}
                                        disabled={isSubmitting}
                                        autoFocus={!item.note}
                                        placeholder={t('cashier.notePlaceholder')}
                                        aria-label={t('cashier.addNote')}
                                        className="mt-2 w-full rounded-lg border border-white/10 bg-surface px-3 py-2 text-sm text-text-primary outline-none focus:border-brand-yellow"
                                    />
                                )}

                                {/* Quantity and line total */}
                                <div className="mt-3 flex items-center justify-between gap-2">
                                    <div className="flex items-center gap-3">
                                        <button
                                            type="button"
                                            onClick={() => onDecrease(item.id)}
                                            disabled={isSubmitting}
                                            className="flex h-11 w-11 items-center justify-center rounded-lg bg-surface hover:text-brand-yellow disabled:opacity-50"
                                            aria-label={t('cashier.decreaseQuantity')}
                                        >
                                            <Minus size={16} />
                                        </button>

                                        {isWholeUnit(item.unit) && item.quickAmounts.length === 0 ? (
                                            <span className="min-w-5 text-center font-semibold">
                                                {item.quantity}
                                            </span>
                                        ) : (
                                            <button
                                                type="button"
                                                onClick={() => onEditQuantity(item.id)}
                                                disabled={isSubmitting}
                                                className="min-h-11 rounded-lg border border-white/10 px-3 font-semibold underline-offset-2 hover:border-brand-yellow hover:underline disabled:opacity-50"
                                                aria-label={t('cashier.changeAmount')}
                                            >
                                                {formatQuantity(item.quantity, item.unit)}
                                            </button>
                                        )}

                                        <button
                                            type="button"
                                            onClick={() => onIncrease(item.id)}
                                            disabled={isSubmitting}
                                            className="flex h-11 w-11 items-center justify-center rounded-lg bg-surface hover:text-brand-yellow disabled:opacity-50"
                                            aria-label={t('cashier.increaseQuantity')}
                                        >
                                            <Plus size={16} />
                                        </button>
                                    </div>

                                    <p className="shrink-0 font-bold text-brand-yellow">
                                        {formatPrice(lineTotal(item))}
                                    </p>
                                </div>
                            </div>
                        ))}
                    </div>
                )}
            </div>

            {/* Total and actions */}
            <div className="border-t border-white/10 pt-3">
                <div className="mb-3 flex items-center justify-between gap-2">
                    <span className="text-text-secondary">
                        {t('cashier.total')}
                    </span>

                    <span className="text-xl font-bold text-brand-yellow">
                        {formatPrice(totalAmount)}
                    </span>
                </div>

                <button
                    type="button"
                    onClick={onClear}
                    disabled={items.length === 0 || isSubmitting}
                    className="w-full rounded-xl border border-white/10 py-2.5 text-sm font-semibold transition hover:bg-surface-light disabled:cursor-not-allowed disabled:opacity-40"
                >
                    {t('cashier.clearOrder')}
                </button>

                <button
                    type="button"
                    onClick={onContinue}
                    disabled={items.length === 0 || isSubmitting || !canContinue}
                    className="mt-2 min-h-12 w-full rounded-xl bg-brand-yellow py-2.5 font-bold text-black transition hover:brightness-95 disabled:cursor-not-allowed disabled:opacity-40"
                >
                    {isSubmitting
                        ? t('cashier.creatingOrder')
                        : continueLabel ?? t('cashier.continueToPayment')}
                </button>
            </div>
        </div>
    )
}

export default OrderCart
