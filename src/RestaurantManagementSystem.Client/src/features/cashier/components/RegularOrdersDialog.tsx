import { useCallback, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { CheckCircle } from 'lucide-react'

import customerApi from '../../../services/api/customerApi'
import { getApiErrorMessage } from '../../../utils/apiError'
import { useLoadEffect } from '../../../hooks/useLoadEffect'
import { formatQuantity } from '../../../utils/units'
import type { TodayRegularOrderDto } from '../../customers/types/customer.types'
import Modal from '../../customers/components/Modal'

interface RegularOrdersDialogProps {
    onLoad: (item: TodayRegularOrderDto) => void
    onClose: () => void
}

/** Regular orders due today; one tap puts one into the cart, where it can still change. */
export default function RegularOrdersDialog({ onLoad, onClose }: RegularOrdersDialogProps) {
    const { t } = useTranslation()
    const [items, setItems] = useState<TodayRegularOrderDto[] | null>(null)
    const [error, setError] = useState<string | null>(null)

    const load = useCallback(async () => {
        try {
            setItems(await customerApi.getTodayRegularOrders())
        } catch (loadError) {
            setError(getApiErrorMessage(loadError, t('customers.errors.loadFailed')))
        }
    }, [t])

    useLoadEffect(load)

    return (
        <Modal title={t('cashier.regularToday')} onClose={onClose}>
            {error && <p className="text-sm text-red-500">{error}</p>}
            {items === null && !error && <p className="text-sm text-text-secondary">{t('common.loading')}</p>}
            {items?.length === 0 && <p className="text-sm text-text-secondary">{t('cashier.regularNone')}</p>}
            <ul className="max-h-[60vh] space-y-2 overflow-y-auto">
                {items?.map((item) => (
                    <li key={item.order.id} className="rounded-xl border border-white/10 p-3">
                        <div className="flex items-start justify-between gap-3">
                            <div className="min-w-0">
                                <p className="font-semibold">{item.order.customerName}</p>
                                <p className="text-xs text-text-secondary">
                                    {item.order.name}
                                    {item.customerAddress && ` · ${item.customerAddress}`}
                                </p>
                            </div>
                            {item.doneOrderNumber !== null ? (
                                <span className="inline-flex shrink-0 items-center gap-1 text-xs text-green-500">
                                    <CheckCircle size={14} /> {t('cashier.regularDone', { number: item.doneOrderNumber })}
                                </span>
                            ) : (
                                <button
                                    type="button"
                                    onClick={() => onLoad(item)}
                                    className="shrink-0 rounded-lg bg-brand-yellow px-3 py-1.5 text-sm font-semibold text-black transition hover:brightness-95"
                                >
                                    {t('cashier.regularLoad')}
                                </button>
                            )}
                        </div>
                        <p className="mt-2 text-sm">
                            {item.order.items
                                .map((line) => `${formatQuantity(line.quantity, line.unit)} ${line.productName}${line.isAvailable ? '' : ' ⚠'}`)
                                .join(', ')}
                        </p>
                        {item.order.note && <p className="mt-1 text-xs text-text-secondary">{item.order.note}</p>}
                    </li>
                ))}
            </ul>
        </Modal>
    )
}
