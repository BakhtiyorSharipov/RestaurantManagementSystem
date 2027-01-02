import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Check, X } from 'lucide-react'

import { formatQuantity } from '../../../utils/units'
import type { ComboDto } from '../../products/types/product.types'
import type { CartComboPart } from '../types/cart.types'

interface ComboDialogProps {
    productName: string
    price: number
    combo: ComboDto
    formatCurrency: (amount: number) => string
    onConfirm: (parts: CartComboPart[], extra: number) => void
    onClose: () => void
}

/** Whole-number pieces read "1 pcs" awkwardly; show the amount only when it is not one piece. */
const amountPrefix = (quantity: number, unit: number) =>
    quantity === 1 && unit === 0 ? '' : `${formatQuantity(quantity, unit)} · `

/**
 * The cashier fills in a combo's choices (drink: pick 1; sauces: up to 2). Required single
 * choices start on the first option, so a plain combo is two taps: the tile and "Add".
 */
export default function ComboDialog({ productName, price, combo, formatCurrency, onConfirm, onClose }: ComboDialogProps) {
    const { t } = useTranslation()

    const [picked, setPicked] = useState<Record<string, string[]>>(() =>
        Object.fromEntries(
            combo.groups.map((group) => [
                group.id,
                group.choices.slice(0, group.minChoices).map((choice) => choice.id),
            ]),
        ),
    )

    const toggle = (groupId: string, choiceId: string, max: number) =>
        setPicked((current) => {
            const selected = current[groupId] ?? []
            if (selected.includes(choiceId)) {
                return { ...current, [groupId]: selected.filter((id) => id !== choiceId) }
            }
            // Pick one: tapping another choice replaces it.
            if (max === 1) return { ...current, [groupId]: [choiceId] }
            if (selected.length >= max) return current
            return { ...current, [groupId]: [...selected, choiceId] }
        })

    const chosen = combo.groups.flatMap((group) =>
        group.choices
            .filter((choice) => (picked[group.id] ?? []).includes(choice.id))
            .map((choice) => ({ group, choice })),
    )
    const extra = chosen.reduce((sum, x) => sum + x.choice.extraPrice, 0)
    const missing = combo.groups.find((group) => (picked[group.id] ?? []).length < group.minChoices)

    const confirm = () => {
        const parts: CartComboPart[] = [
            ...combo.items.map((item) => ({
                choiceId: null,
                name: item.productName,
                groupName: null,
                extraPrice: 0,
                quantity: item.quantity,
                unit: item.unit,
            })),
            ...chosen.map(({ group, choice }) => ({
                choiceId: choice.id,
                name: choice.productName,
                groupName: group.name,
                extraPrice: choice.extraPrice,
                quantity: choice.quantity,
                unit: choice.unit,
            })),
        ]
        onConfirm(parts, extra)
    }

    const rule = (min: number, max: number) =>
        min === max
            ? t('combo.pickExactly', { count: min })
            : min === 0
              ? t('combo.pickUpTo', { count: max })
              : t('combo.pickBetween', { min, max })

    return (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 p-4" onClick={onClose}>
            <div
                role="dialog"
                aria-modal="true"
                aria-label={productName}
                className="flex max-h-[90vh] w-full max-w-lg flex-col rounded-2xl bg-card p-5 shadow-2xl"
                onClick={(event) => event.stopPropagation()}
            >
                <div className="flex items-start justify-between gap-4 border-b border-border pb-4">
                    <div>
                        <h2 className="text-lg font-bold">{productName}</h2>
                        {combo.items.length > 0 && (
                            <p className="mt-1 text-sm text-text-secondary">
                                {combo.items.map((item) => amountPrefix(item.quantity, item.unit) + item.productName).join(' + ')}
                            </p>
                        )}
                    </div>
                    <button type="button" onClick={onClose} className="rounded-lg p-2 text-text-secondary hover:bg-white/5" aria-label={t('common.close')}>
                        <X size={18} />
                    </button>
                </div>

                <div className="mt-4 flex-1 space-y-5 overflow-y-auto">
                    {combo.groups.map((group) => {
                        const selected = picked[group.id] ?? []
                        return (
                            <section key={group.id}>
                                <div className="mb-2 flex items-baseline justify-between gap-2">
                                    <h3 className="font-semibold">{group.name}</h3>
                                    <span className="text-xs text-text-secondary">{rule(group.minChoices, group.maxChoices)}</span>
                                </div>
                                <div className="grid grid-cols-2 gap-2">
                                    {group.choices.map((choice) => {
                                        const isOn = selected.includes(choice.id)
                                        const isFull = !isOn && group.maxChoices > 1 && selected.length >= group.maxChoices
                                        return (
                                            <button
                                                key={choice.id}
                                                type="button"
                                                disabled={isFull}
                                                onClick={() => toggle(group.id, choice.id, group.maxChoices)}
                                                className={`flex min-h-14 items-center justify-between gap-2 rounded-xl border px-3 py-2 text-left text-sm transition disabled:opacity-40 ${
                                                    isOn
                                                        ? 'border-brand-yellow bg-brand-yellow/10 font-semibold'
                                                        : 'border-border hover:border-brand-yellow/50'
                                                }`}
                                            >
                                                <span className="min-w-0 break-words">
                                                    {amountPrefix(choice.quantity, choice.unit)}
                                                    {choice.productName}
                                                    {choice.extraPrice > 0 && (
                                                        <span className="block text-xs font-normal text-text-secondary">
                                                            +{formatCurrency(choice.extraPrice)}
                                                        </span>
                                                    )}
                                                </span>
                                                {isOn && <Check size={16} className="shrink-0 text-brand-yellow" />}
                                            </button>
                                        )
                                    })}
                                </div>
                            </section>
                        )
                    })}
                </div>

                <div className="mt-4 border-t border-border pt-4">
                    {missing && (
                        <p className="mb-2 text-sm text-red-400">
                            {t('combo.chooseIn', { name: missing.name })}
                        </p>
                    )}
                    <button
                        type="button"
                        disabled={Boolean(missing)}
                        onClick={confirm}
                        className="w-full rounded-xl bg-brand-yellow px-4 py-3 font-semibold text-black disabled:opacity-40"
                    >
                        {t('combo.add', { price: formatCurrency(price + extra) })}
                    </button>
                </div>
            </div>
        </div>
    )
}
