import { useState } from 'react'
import { useTranslation } from 'react-i18next'

import customerApi from '../../../services/api/customerApi'
import { useRestaurantSettings } from '../../../app/providers/RestaurantSettingsProvider'
import { getApiErrorMessage } from '../../../utils/apiError'
import type { CustomerListDto, CustomerPaymentDto } from '../types/customer.types'
import Modal from './Modal'
import { formatMoney, inputClass, parseAmount, primaryButton, secondaryButton } from './format'

interface CustomerPaymentDialogProps {
    customer: Pick<CustomerListDto, 'id' | 'name' | 'balance'>
    onSaved: (payment: CustomerPaymentDto) => void
    onClose: () => void
}

/** Money a customer pays towards what they owe. */
export default function CustomerPaymentDialog({ customer, onSaved, onClose }: CustomerPaymentDialogProps) {
    const { t } = useTranslation()
    const { settings } = useRestaurantSettings()
    const providers = settings?.nonCashProviders ?? []
    const choices = [
        { key: 'cash', method: 0, provider: null as string | null, label: t('cashier.cash') },
        ...(providers.length === 0
            ? [{ key: 'noncash', method: 1, provider: null as string | null, label: t('cashier.nonCash') }]
            : providers.map((name) => ({ key: `noncash-${name}`, method: 1, provider: name as string | null, label: name }))),
    ]

    const [amount, setAmount] = useState(customer.balance > 0 ? customer.balance.toFixed(2) : '')
    const [choice, setChoice] = useState(choices[0].key)
    const [note, setNote] = useState('')
    const [isSaving, setIsSaving] = useState(false)
    const [error, setError] = useState<string | null>(null)

    const save = async () => {
        const value = parseAmount(amount)
        if (!Number.isFinite(value) || value <= 0) {
            setError(t('customers.errors.invalidAmount'))
            return
        }

        const picked = choices.find((item) => item.key === choice) ?? choices[0]

        try {
            setIsSaving(true)
            setError(null)
            onSaved(await customerApi.recordPayment(customer.id, {
                amount: Math.round(value * 100) / 100,
                method: picked.method,
                provider: picked.provider,
                note: note.trim() || null,
            }))
        } catch (saveError) {
            setError(getApiErrorMessage(saveError, t('customers.errors.paymentFailed')))
        } finally {
            setIsSaving(false)
        }
    }

    return (
        <Modal title={t('customers.payment.title', { name: customer.name })} onClose={onClose}>
            <form
                className="space-y-3"
                onSubmit={(event) => {
                    event.preventDefault()
                    void save()
                }}
            >
                <p className="text-sm text-text-secondary">
                    {t('customers.balance')}: <span className="font-semibold text-text-primary">{formatMoney(customer.balance)}</span>
                </p>
                <label className="block text-sm">
                    {t('customers.payment.amount')}
                    <input className={`${inputClass} mt-1 text-lg`} value={amount} inputMode="decimal" autoFocus
                        onChange={(event) => setAmount(event.target.value)} />
                </label>
                <div className="flex flex-wrap gap-2">
                    {choices.map((item) => (
                        <button
                            key={item.key}
                            type="button"
                            onClick={() => setChoice(item.key)}
                            className={`rounded-xl border px-4 py-2 text-sm font-medium transition ${
                                choice === item.key
                                    ? 'border-brand-yellow bg-brand-yellow/15 text-brand-yellow'
                                    : 'border-white/10 hover:bg-white/5'
                            }`}
                        >
                            {item.label}
                        </button>
                    ))}
                </div>
                <label className="block text-sm">
                    {t('customers.payment.note')}
                    <input className={`${inputClass} mt-1`} value={note} maxLength={200}
                        onChange={(event) => setNote(event.target.value)} />
                </label>

                {error && <p className="text-sm text-red-500">{error}</p>}

                <div className="flex justify-end gap-2 pt-2">
                    <button type="button" className={secondaryButton} onClick={onClose}>{t('common.cancel')}</button>
                    <button type="submit" className={primaryButton} disabled={isSaving}>
                        {isSaving ? t('common.saving') : t('customers.payment.save')}
                    </button>
                </div>
            </form>
        </Modal>
    )
}
