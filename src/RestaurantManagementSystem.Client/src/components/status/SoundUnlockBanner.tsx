import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Volume2 } from 'lucide-react'

import {
    enableNotificationSound,
    getNotificationSoundPreference,
    isNotificationSoundReady,
    onNotificationSoundReadyChange,
} from '../../services/notifications/notificationSound'

interface Props {
    /** The page's own "sound on" state, so the banner follows its toggle. */
    isSoundEnabled: boolean
}

/**
 * After a reload the browser keeps sound off until someone touches the page, even though
 * sound is switched on. This asks for that one tap, so new orders are not missed silently.
 */
export default function SoundUnlockBanner({ isSoundEnabled }: Props) {
    const { t } = useTranslation()
    const [isReady, setIsReady] = useState(isNotificationSoundReady)

    useEffect(() => onNotificationSoundReadyChange(setIsReady), [])

    if (!isSoundEnabled || !getNotificationSoundPreference() || isReady) {
        return null
    }

    return (
        <button
            type="button"
            onClick={() => void enableNotificationSound().catch(() => undefined)}
            className="flex w-full items-center justify-center gap-2 rounded-lg bg-amber-500 px-4 py-3 text-sm font-semibold text-black"
        >
            <Volume2 size={18} />
            {t('sound.tapToEnable')}
        </button>
    )
}
