
import {
    createContext,
    useContext,
    useEffect,
    useState,
    useCallback,
    type ReactNode,
} from 'react'

type Theme = 'dark' | 'light'

export interface RestaurantColors {
    primaryColor: string
    accentColor: string
}

interface ThemeContextType {
    theme: Theme
    toggleTheme: () => void
    setRestaurantColors: (colors: RestaurantColors) => void
}

interface ThemeProviderProps {
    children: ReactNode
}

const defaultRestaurantColors: RestaurantColors = {
    primaryColor: '#171717',
    accentColor: '#FACC15',
}

const ThemeContext = createContext<ThemeContextType | undefined>(undefined)

export function ThemeProvider({ children }: ThemeProviderProps) {
    const [theme, setTheme] = useState<Theme>(() => {
        const savedTheme = localStorage.getItem('theme')
        return savedTheme === 'light' ? 'light' : 'dark'
    })

    const [restaurantColors, setRestaurantColorsState] =
        useState<RestaurantColors>(defaultRestaurantColors)

    const setRestaurantColors = useCallback(
        (colors: RestaurantColors) => {
            setRestaurantColorsState(colors)
        },
        [],
    )

    useEffect(() => {
        const root = document.documentElement

        root.classList.toggle('dark', theme === 'dark')
        root.classList.toggle('light', theme === 'light')

        localStorage.setItem('theme', theme)
    }, [theme])

    useEffect(() => {
        const root = document.documentElement

        root.style.setProperty(
            '--restaurant-primary-color',
            restaurantColors.primaryColor,
        )

        root.style.setProperty(
            '--restaurant-accent-color',
            restaurantColors.accentColor,
        )
    }, [restaurantColors])

    const toggleTheme = () => {
        setTheme((currentTheme) =>
            currentTheme === 'dark' ? 'light' : 'dark',
        )
    }

    return (
        <ThemeContext.Provider
            value={{
                theme,
                toggleTheme,
                setRestaurantColors,
            }}
        >
            {children}
        </ThemeContext.Provider>
    )
}

// The hook lives next to its provider on purpose.
// eslint-disable-next-line react-refresh/only-export-components
export function useTheme() {
    const context = useContext(ThemeContext)

    if (!context) {
        throw new Error('useTheme must be used within a ThemeProvider')
    }

    return context
}
