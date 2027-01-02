import { useState } from 'react'
import { useTranslation } from 'react-i18next'

import customerApi from '../../../services/api/customerApi'
import { getApiErrorMessage } from '../../../utils/apiError'
import type { CustomerListDto } from '../types/customer.types'
import Modal from './Modal'
import { inputClass, parseAmount, primaryButton, secondaryButton } from './format'

interface CustomerFormDialogProps {
    /** Null adds a new customer. */
    customer: (CustomerListDto & { notes?: string | null }) | null
    /** Managers set pay later and the limit; a cashier only adds the contact details. */
    canManageAccount: boolean
    initialPhone?: string
    onSaved: (customer: CustomerListDto) => void
    onClose: () => void
}

export default function CustomerFormDialog({
    customer,
    canManageAccount,
    initialPhone = '',
    onSaved,
    onClose,
}: CustomerFormDialogProps) {
    const { t } = useTranslation()
    const [name, setName] = useState(customer?.name ?? '')
    const [phone, setPhone] = useState(customer?.phone ?? initialPhone)
    const [address, setAddress] = useState(customer?.address ?? '')
    const [notes, setNotes] = useState(customer?.notes ?? '')
    const [allowPayLater, setAllowPayLater] = useState(customer?.allowPayLater ?? false)
    const [creditLimit, setCreditLimit] = useState(customer?.creditLimit?.toString() ?? '')
    const [isSaving, setIsSaving] = useState(false)
    const [error, setError] = useState<string | null>(null)

    const save = async () => {
        if (!name.trim()) {
            setError(t('customers.errors.nameRequired'))
            return
        }

        const limit = creditLimit.trim() === '' ? null : parseAmount(creditLimit)
        if (limit !== null && (!Number.isFinite(limit) || limit < 0)) {
            setError(t('customers.errors.invalidLimit'))
            return
        }

        const request = {
            name: name.trim(),
            phone: phone.trim() || null,
            address: address.trim() || null,
            notes: notes.trim() || null,
            allowPayLater,
            creditLimit: limit,
        }

        try {
            setIsSaving(true)
            setError(null)
            const saved = customer
                ? await customerApi.updateCustomer(customer.id, request)
                : await customerApi.createCustomer(request)
            onSaved(saved)
        } catch (saveError) {
            setError(getApiErrorMessage(saveError, t('customers.errors.saveFailed')))
        } finally {
            setIsSaving(false)
        }
    }

    return (
        <Modal title={customer ? t('customers.edit') : t('customers.add')} onClose={onClose}>
            <form
                className="space-y-3"
                onSubmit={(event) => {
                    event.preventDefault()
                    void save()
                }}
            >
                <label className="block text-sm">
                    {t('customers.fields.name')}
                    <input className={`${inputClass} mt-1`} value={name} maxLength={150} autoFocus
                        onChange={(event) => setName(event.target.value)} />
                </label>
                <label className="block text-sm">
                    {t('customers.fields.phone')}
                    <input className={`${inputClass} mt-1`} value={phone} maxLength={30} inputMode="tel"
                        onChange={(event) => setPhone(event.target.value)} />
                </label>
                <label className="block text-sm">
                    {t('customers.fields.address')}
                    <input className={`${inputClass} mt-1`} value={address} maxLength={500}
                        onChange={(event) => setAddress(event.target.value)} />
                </label>
                <label className="block text-sm">
                    {t('customers.fields.notes')}
                    <textarea className={`${inputClass} mt-1`} value={notes} maxLength={500} rows={2}
                        onChange={(event) => setNotes(event.target.value)} />
                </label>

                {canManageAccount && (
                    <div className="space-y-3 rounded-xl border border-white/10 p-3">
                        <label className="flex cursor-pointer items-start gap-3 text-sm">
                            <input type="checkbox" className="mt-1 h-4 w-4 accent-brand-yellow" checked={allowPayLater}
                                onChange={(event) => setAllowPayLater(event.target.checked)} />
                            <span>
                                <span className="block font-medium">{t('customers.fields.allowPayLater')}</span>
                                <span className="block text-xs text-text-secondary">{t('customers.fields.allowPayLaterHint')}</span>
                            </span>
                        </label>
                        {allowPayLater && (
                            <label className="block text-sm">
                                {t('customers.fields.creditLimit')}
                                <input className={`${inputClass} mt-1`} value={creditLimit} inputMode="decimal"
                                    placeholder={t('customers.fields.noLimit')}
                                    onChange={(event) => setCreditLimit(event.target.value)} />
                            </label>
                        )}
                    </div>
                )}

                {error && <p className="text-sm text-red-500">{error}</p>}

                <div className="flex justify-end gap-2 pt-2">
                    <button type="button" className={secondaryButton} onClick={onClose}>{t('common.cancel')}</button>
                    <button type="submit" className={primaryButton} disabled={isSaving}>
                        {isSaving ? t('common.saving') : t('common.save')}
                    </button>
                </div>
            </form>
        </Modal>
    )
}
