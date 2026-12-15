
import {
    createContext,
    useCallback,
    useContext,
    useEffect,
    useState,
    type ReactNode,
} from 'react'

import settingsApi from '../../services/api/settingsApi'
import { useTheme } from './ThemeProvider'

import type { RestaurantSettingsDto } from '../../features/settings/types/settings.types'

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
                accentColor: result.accentColor
            })
        } catch (error) {
            console.error('Failed to load restaurant settings:', error)
            throw error
        } finally {
            setIsLoading(false)
        }
    }, [setRestaurantColors])

    useEffect(() => {
        void refreshSettings().catch(() => {
            // Error is already logged by refreshSettings.
        })
    }, [refreshSettings])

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

export function useRestaurantSettings() {
    const context = useContext(RestaurantSettingsContext)

    if (!context) {
        throw new Error(
            'useRestaurantSettings must be used within RestaurantSettingsProvider',
        )
    }

    return context
}
