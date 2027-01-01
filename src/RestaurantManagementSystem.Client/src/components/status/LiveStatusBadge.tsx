import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { WifiOff } from 'lucide-react'

import {
    getRestaurantHubStatus,
    onRestaurantHubStatus,
    type RestaurantHubStatus,
} from '../../services/signalr/restaurantHub'

/**
 * Shown only while live updates are down, so staff know the screen may be behind.
 * The screen keeps refreshing on its own and the connection retries until it is back.
 */
export default function LiveStatusBadge() {
    const { t } = useTranslation()
    const [status, setStatus] = useState<RestaurantHubStatus>(getRestaurantHubStatus)
    // Give the first connection a moment before warning anyone.
    const [isSettled, setIsSettled] = useState(false)

    useEffect(() => onRestaurantHubStatus(setStatus), [])

    useEffect(() => {
        const timer = window.setTimeout(() => setIsSettled(true), 5000)
        return () => window.clearTimeout(timer)
    }, [])

    if (status === 'connected' || !isSettled) {
        return null
    }

    return (
        <div
            role="status"
            className="fixed bottom-4 left-4 z-50 flex items-center gap-2 rounded-lg bg-red-600 px-3 py-2 text-sm font-semibold text-white shadow-lg"
        >
            <WifiOff size={16} />
            {t('live.reconnecting')}
        </div>
    )
}
