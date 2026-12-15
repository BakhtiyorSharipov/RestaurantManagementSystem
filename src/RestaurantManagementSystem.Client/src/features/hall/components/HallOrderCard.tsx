
import { useTranslation } from 'react-i18next'
import type { HallActiveOrderResponse } from '../types/hall.types'

interface HallOrderCardProps {
    order: HallActiveOrderResponse
}

export default function HallOrderCard({ order }: HallOrderCardProps) {
    const { t } = useTranslation()

    return (
        <div className="rounded-xl border border-border bg-card p-5 shadow-sm transition-colors">
            <p className="text-sm font-medium text-muted-foreground">
                {t('hall.orderNumber')}
            </p>

            <p className="mt-2 text-4xl font-extrabold tracking-tight">
                #{order.dailyOrderNumber}
            </p>
        </div>
    )
}
