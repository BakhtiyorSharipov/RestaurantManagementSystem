
import {
    createContext,
    useCallback,
    useContext,
    useEffect,
    useState,
    type ReactNode,
} from 'react'

import settingsApi from '../../services/api/settingsApi'
import { getImageUrl } from '../../utils/imageUtils'
import { useTheme } from './ThemeProvider'

import type { RestaurantSettingsDto } from '../../features/settings/types/settings.types'
import { useLoadEffect } from '../../hooks/useLoadEffect'

interface RestaurantSettingsContextType {
    settings: RestaurantSettingsDto | null
    isLoading: boolean
    refreshSettings: () => Promise<void>
}

const RestaurantSettingsContext =
    createContext<RestaurantSettingsContextType | undefined>(undefined)

interface Props {
    children: ReactNode
}

export function RestaurantSettingsProvider({ children }: Props) {
    const [settings, setSettings] = useState<RestaurantSettingsDto | null>(null)
    const [isLoading, setIsLoading] = useState(true)

    const { setRestaurantColors } = useTheme()

    const refreshSettings = useCallback(async () => {
        try {
            setIsLoading(true)

            const result = await settingsApi.get()

            setSettings(result)

            setRestaurantColors({
                primaryColor: result.primaryColor,
                accentColor: result.accentColor,
            })
        } catch (error) {
            console.error('Failed to load restaurant settings:', error)
            throw error
        } finally {
            setIsLoading(false)
        }
    }, [setRestaurantColors])

    // Failures are logged in refreshSettings; the app keeps its default look.
    useLoadEffect(useCallback(() => refreshSettings().catch(() => undefined), [refreshSettings]))

    useEffect(() => {
        if (!settings) {
            return
        }

        document.title = settings.restaurantName

        let favicon = document.querySelector<HTMLLinkElement>(
            "link[rel~='icon']",
        )

        if (!favicon) {
            favicon = document.createElement('link')
            favicon.rel = 'icon'
            document.head.appendChild(favicon)
        }

        if (settings.logoUrl) {
            favicon.href = getImageUrl(settings.logoUrl) ?? '/favicon.svg'
        } else {
            favicon.href = '/favicon.svg'
        }

        favicon.type = ''
    }, [settings])

    return (
        <RestaurantSettingsContext.Provider
            value={{
                settings,
                isLoading,
                refreshSettings,
            }}
        >
            {children}
        </RestaurantSettingsContext.Provider>
    )
}

// The hook lives next to its provider on purpose.
// eslint-disable-next-line react-refresh/only-export-components
export function useRestaurantSettings() {
    const context = useContext(RestaurantSettingsContext)

    if (!context) {
        throw new Error(
            'useRestaurantSettings must be used within RestaurantSettingsProvider',
        )
    }

    return context
}
