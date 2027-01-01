import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { X } from 'lucide-react'

import { formatQuantity, isValidQuantity, isWholeUnit, unitLabel } from '../../../utils/units'

interface AmountDialogProps {
    productName: string
    unit: number
    unitPrice: number
    quickAmounts: number[]
    initialAmount?: number
    formatCurrency: (amount: number) => string
    onConfirm: (amount: number) => void
    onClose: () => void
}

/**
 * Picks how much of a product to sell: the owner's quick amounts (1, 5, 10, 25 kg) or any amount
 * typed in, with the price shown before adding. Used for weight, volume and bulk products.
 */
export default function AmountDialog({
    productName,
    unit,
    unitPrice,
    quickAmounts,
    initialAmount,
    formatCurrency,
    onConfirm,
    onClose,
}: AmountDialogProps) {
    const { t } = useTranslation()
    const [text, setText] = useState(initialAmount ? String(initialAmount) : '')

    const amount = Number(text.replace(',', '.'))
    const isValid = text.trim() !== '' && isValidQuantity(amount, unit)
    const total = isValid ? Math.round(unitPrice * amount * 100) / 100 : null

    return (
        <div
            className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 p-4"
            onClick={onClose}
        >
            <div
                role="dialog"
                aria-modal="true"
                aria-label={productName}
                className="w-full max-w-md rounded-2xl bg-card p-5 shadow-2xl"
                onClick={(event) => event.stopPropagation()}
            >
                <div className="flex items-start justify-between gap-4 border-b border-border pb-4">
                    <div>
                        <h2 className="text-lg font-bold">{productName}</h2>
                        <p className="mt-1 text-sm text-text-secondary">
                            {formatCurrency(unitPrice)} / {unitLabel(unit)}
                        </p>
                    </div>
                    <button
                        type="button"
                        onClick={onClose}
                        className="flex h-11 w-11 items-center justify-center rounded-lg text-text-secondary hover:bg-surface-light"
                        aria-label={t('common.close')}
                    >
                        <X size={20} />
                    </button>
                </div>

                {quickAmounts.length > 0 && (
                    <div className="grid grid-cols-3 gap-2 pt-4">
                        {quickAmounts.map((quick) => (
                            <button
                                key={quick}
                                type="button"
                                onClick={() => onConfirm(quick)}
                                className="min-h-14 rounded-xl border border-white/10 bg-surface-light text-base font-bold transition hover:border-brand-yellow"
                            >
                                {formatQuantity(quick, unit)}
                            </button>
                        ))}
                    </div>
                )}

                <form
                    className="space-y-3 pt-4"
                    onSubmit={(event) => {
                        event.preventDefault()
                        if (isValid) onConfirm(amount)
                    }}
                >
                    <label className="block text-sm font-medium" htmlFor="amount-input">
                        {t('cashier.otherAmount', { unit: unitLabel(unit) })}
                    </label>
                    <input
                        id="amount-input"
                        type="number"
                        inputMode={isWholeUnit(unit) ? 'numeric' : 'decimal'}
                        min={0}
                        step={isWholeUnit(unit) ? 1 : 0.001}
                        autoFocus={quickAmounts.length === 0}
                        value={text}
                        onChange={(event) => setText(event.target.value)}
                        className="w-full rounded-lg border border-white/10 bg-surface px-3 py-3 text-lg font-semibold outline-none focus:border-brand-yellow"
                    />

                    {text.trim() !== '' && !isValid && (
                        <p className="text-sm text-red-500">
                            {isWholeUnit(unit) ? t('cashier.wholeAmountOnly') : t('cashier.invalidAmount')}
                        </p>
                    )}

                    <button
                        type="submit"
                        disabled={!isValid}
                        className="min-h-12 w-full rounded-xl bg-brand-yellow font-bold text-black disabled:opacity-40"
                    >
                        {total === null
                            ? t('cashier.addToOrder')
                            : t('cashier.addAmount', {
                                amount: formatQuantity(amount, unit),
                                total: formatCurrency(total),
                            })}
                    </button>
                </form>
            </div>
        </div>
    )
}
