import { useTranslation } from 'react-i18next'

import type { RestaurantSettingsDto } from '../../settings/types/settings.types'
import type { GetOrderByIdResponse } from '../types/order.types'
import { formatComboPart, formatQuantity } from '../../../utils/units'

interface Props {
    order: GetOrderByIdResponse
    settings: RestaurantSettingsDto | null
}

const formatMoney = (amount: number) =>
    new Intl.NumberFormat('tg-TJ', { style: 'currency', currency: 'TJS' }).format(amount)

/**
 * A4 delivery note for the customer to sign: who delivers what to whom. Hidden on screen;
 * printed with printA4().
 */
export default function DeliveryNote({ order, settings }: Props) {
    const { t, i18n } = useTranslation()
    const payment = order.payment
    const paymentText = !payment || payment.status !== 1
        ? t('deliveryNote.unpaid')
        : payment.method === 2
            ? t('deliveryNote.onAccount')
            : payment.method === 0
                ? t('cashier.cash')
                : payment.provider ?? t('cashier.nonCash')

    return (
        <div className="a4-print-area hidden">
            <div style={{ display: 'flex', justifyContent: 'space-between', gap: '24px' }}>
                <div>
                    <p style={{ fontSize: '16pt', fontWeight: 'bold', margin: 0 }}>{settings?.restaurantName}</p>
                    {settings?.address && <p style={{ margin: '2px 0' }}>{settings.address}</p>}
                    {settings?.phoneNumber && <p style={{ margin: '2px 0' }}>{settings.phoneNumber}</p>}
                </div>
                <div style={{ textAlign: 'right' }}>
                    <p style={{ fontSize: '14pt', fontWeight: 'bold', margin: 0 }}>
                        {t('deliveryNote.title', { number: order.dailyOrderNumber })}
                    </p>
                    <p style={{ margin: '2px 0' }}>{new Date(order.createdAtUtc).toLocaleString(i18n.language)}</p>
                </div>
            </div>

            <div style={{ margin: '16px 0' }}>
                <p style={{ margin: '2px 0' }}><b>{t('deliveryNote.customer')}:</b> {order.customerName ?? '—'}</p>
                {order.customerPhone && <p style={{ margin: '2px 0' }}><b>{t('deliveryNote.phone')}:</b> {order.customerPhone}</p>}
                {order.deliveryAddress && <p style={{ margin: '2px 0' }}><b>{t('deliveryNote.address')}:</b> {order.deliveryAddress}</p>}
                {order.deliveryInstructions && <p style={{ margin: '2px 0' }}><b>{t('deliveryNote.instructions')}:</b> {order.deliveryInstructions}</p>}
            </div>

            <table>
                <thead>
                    <tr>
                        <th style={{ textAlign: 'left' }}>#</th>
                        <th style={{ textAlign: 'left' }}>{t('deliveryNote.item')}</th>
                        <th style={{ textAlign: 'right' }}>{t('deliveryNote.quantity')}</th>
                        <th style={{ textAlign: 'right' }}>{t('deliveryNote.price')}</th>
                        <th style={{ textAlign: 'right' }}>{t('deliveryNote.total')}</th>
                    </tr>
                </thead>
                <tbody>
                    {order.items.map((item, index) => (
                        <tr key={`${item.productId}-${index}`}>
                            <td>{index + 1}</td>
                            <td>
                                {item.productName}
                                {item.options.length > 0 && ` (${item.options.map((option) => option.optionName).join(', ')})`}
                                {(item.components?.length ?? 0) > 0 && (
                                    <div style={{ fontSize: '9pt' }}>
                                        {item.components!.map((part) => formatComboPart(part.productName, part.quantity, part.unit)).join(', ')}
                                    </div>
                                )}
                                {item.note && <div style={{ fontSize: '9pt' }}>{item.note}</div>}
                            </td>
                            <td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>{formatQuantity(item.quantity, item.unit)}</td>
                            <td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>{formatMoney(item.unitPrice)}</td>
                            <td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>{formatMoney(item.lineTotal)}</td>
                        </tr>
                    ))}
                    <tr>
                        <td colSpan={4} style={{ textAlign: 'right', fontWeight: 'bold' }}>{t('deliveryNote.grandTotal')}</td>
                        <td style={{ textAlign: 'right', fontWeight: 'bold', whiteSpace: 'nowrap' }}>{formatMoney(order.totalAmount)}</td>
                    </tr>
                </tbody>
            </table>

            <p style={{ marginTop: '12px' }}><b>{t('deliveryNote.payment')}:</b> {paymentText}</p>

            <div style={{ display: 'flex', justifyContent: 'space-between', gap: '48px', marginTop: '48px' }}>
                {[t('deliveryNote.deliveredBy'), t('deliveryNote.receivedBy')].map((label) => (
                    <div key={label} style={{ flex: 1 }}>
                        <div style={{ borderTop: '1px solid #000', paddingTop: '4px' }}>{label}</div>
                    </div>
                ))}
            </div>
        </div>
    )
}
