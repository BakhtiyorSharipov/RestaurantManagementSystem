import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Clock } from 'lucide-react'

import { getSessionEndsAt, useAuth } from '../../app/providers/AuthProvider'

// Owners' sessions last 30 minutes; warn this long before the end.
const WARN_BEFORE_MS = 2 * 60 * 1000

/**
 * Warns shortly before the session ends, so a half-filled form (a new product, an expense) is not
 * lost to a sudden sign-out, and offers to stay signed in.
 */
export default function SessionExpiryBanner() {
    const { t } = useTranslation()
    const { extendSession } = useAuth()
    const [now, setNow] = useState(() => Date.now())
    const [isExtending, setIsExtending] = useState(false)
    const [failed, setFailed] = useState(false)

    useEffect(() => {
        const timer = window.setInterval(() => setNow(Date.now()), 1000)
        return () => window.clearInterval(timer)
    }, [])

    const endsAt = getSessionEndsAt()
    const remaining = endsAt === null ? null : endsAt - now

    if (remaining === null || remaining > WARN_BEFORE_MS || remaining <= 0) {
        return null
    }

    const seconds = Math.ceil(remaining / 1000)
    const label = `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`

    const stay = async () => {
        setIsExtending(true)
        setFailed(false)

        try {
            await extendSession()
        } catch {
            setFailed(true)
        } finally {
            setIsExtending(false)
        }
    }

    return (
        <div
            role="alert"
            className="fixed bottom-4 right-4 z-50 flex max-w-sm items-center gap-3 rounded-xl bg-amber-500 px-4 py-3 text-sm font-semibold text-black shadow-lg"
        >
            <Clock size={18} className="shrink-0" />
            <span>
                {failed ? t('session.extendFailed') : t('session.endingSoon', { time: label })}
            </span>
            <button
                type="button"
                onClick={() => void stay()}
                disabled={isExtending}
                className="min-h-10 shrink-0 rounded-lg bg-black px-3 text-white disabled:opacity-60"
            >
                {t('session.staySignedIn')}
            </button>
        </div>
    )
}
