
import { useTranslation } from 'react-i18next'

import { getImageUrl } from '../../../utils/imageUtils'

import type { RestaurantSettingsDto } from '../../settings/types/settings.types'
import type { GetOrderByIdResponse } from '../types/order.types'
import { formatComboPart, formatQuantity } from '../../../utils/units'

interface Props {
    order: GetOrderByIdResponse
    settings: RestaurantSettingsDto | null
}

function formatCurrency(amount: number) {
    return new Intl.NumberFormat('tg-TJ', {
        style: 'currency',
        currency: 'TJS',
    }).format(amount)
}

function OrderReceipt({ order, settings }: Props) {
    const { t, i18n } = useTranslation()

    const localeMap: Record<string, string> = {
        tg: 'tg-TJ',
        ru: 'ru-RU',
        en: 'en-US',
    }

    const locale = localeMap[i18n.language.split('-')[0]] ?? 'tg-TJ'

    const formatDate = (date: string) =>
        new Date(date).toLocaleString(locale)

    const orderTypeLabels: Record<number, string> = {
        0: t('cashier.dineIn'),
        1: t('cashier.takeaway'),
        2: t('cashier.delivery'),
    }

    const paymentMethodLabels: Record<number, string> = {
        0: t('cashier.cash'),
        1: t('cashier.nonCash'),
        2: t('cashier.payLater'),
    }

    const logoUrl = getImageUrl(settings?.logoUrl)

    return (
        <div className="receipt-print-root">
            <header className="receipt-header">
                {logoUrl && (
                    <img
                        src={logoUrl}
                        alt={settings?.restaurantName ?? 'Restaurant'}
                        className="receipt-logo"
                    />
                )}

                <h1>{settings?.restaurantName}</h1>

                {settings?.phoneNumber && (
                    <p>{settings.phoneNumber}</p>
                )}

                {settings?.address && (
                    <p>{settings.address}</p>
                )}
            </header>

            <div className="receipt-divider" />

            <section className="receipt-order-info">
                <h2>
                    {t('receipt.orderNumber', {
                        number: order.dailyOrderNumber,
                    })}
                </h2>

                <p>{formatDate(order.paidAtUtc ?? order.createdAtUtc)}</p>

                <p>
                    {t('receipt.orderType')}:{' '}
                    {orderTypeLabels[order.orderType] ?? t('common.unknown')}
                    {order.tableNumber && ` · ${t('cashier.table')} ${order.tableNumber}`}
                </p>

                {order.customerName && (
                    <p>
                        {t('receipt.customer')}: {order.customerName}
                    </p>
                )}

                {order.customerPhone && (
                    <p>
                        {t('receipt.phone')}: {order.customerPhone}
                    </p>
                )}

                {order.orderType === 2 && order.deliveryAddress && (
                    <p>
                        {t('receipt.address')}: {order.deliveryAddress}
                    </p>
                )}
            </section>

            <div className="receipt-divider" />

            <section>
                <h2>{t('receipt.items')}</h2>

                {order.items.map((item, index) => (
                    <div
                        key={`${item.productId}-${index}`}
                        className="receipt-item"
                    >
                        <div className="receipt-item-heading">
                            <span>{item.productName}</span>
                            <span>{formatCurrency(item.lineTotal)}</span>
                        </div>

                        <p>
                            {item.unit ? formatQuantity(item.quantity, item.unit) : item.quantity} × {formatCurrency(item.unitPrice)}
                        </p>

                        {item.components?.map((part, partIndex) => (
                            <p key={`${part.productId}-${partIndex}`} className="receipt-option">
                                · {formatComboPart(part.productName, part.quantity, part.unit)}
                                {part.extraPrice > 0 && ` (+${formatCurrency(part.extraPrice)})`}
                            </p>
                        ))}

                        {item.note && <p className="receipt-option">“{item.note}”</p>}

                        {item.options?.map((option, optionIndex) => (
                            <p
                                key={`${option.optionName}-${optionIndex}`}
                                className="receipt-option"
                            >
                                {option.type === 1 ? '−' : '+'}{' '}
                                {option.optionName}

                                {option.additionalPrice > 0 &&
                                    ` (${formatCurrency(option.additionalPrice)})`}
                            </p>
                        ))}
                    </div>
                ))}
            </section>

            <div className="receipt-divider" />

            <section className="receipt-total">
                <span>{t('receipt.total')}</span>
                <strong>{formatCurrency(order.totalAmount)}</strong>
            </section>

            {order.payment && (
                <section className="receipt-payment">
                    <p>
                        {t('receipt.paymentMethod')}:{' '}
                        {order.payment.method === null
                            ? '-'
                            : paymentMethodLabels[order.payment.method] ??
                            t('common.unknown')}
                        {order.payment.provider && ` (${order.payment.provider})`}
                    </p>

                    {order.payment.amountReceived != null && (
                        <p>
                            {t('cashier.amountReceived')}: {formatCurrency(order.payment.amountReceived)} ·{' '}
                            {t('cashier.change')}: {formatCurrency(order.payment.changeGiven ?? 0)}
                        </p>
                    )}

                    <p>
                        {t('receipt.paymentStatus')}: {t('cashier.paymentSucceeded')}
                    </p>
                </section>
            )}

            <div className="receipt-divider" />

            <footer className="receipt-footer">
                <p>{t('receipt.thankYou')}</p>
                <p>{settings?.restaurantName}</p>
            </footer>
        </div>
    )
}

export default OrderReceipt
