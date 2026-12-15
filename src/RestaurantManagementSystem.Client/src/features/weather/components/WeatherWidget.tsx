
import { useEffect, useState } from 'react'
import {
    Sun,
    Moon,
    Cloud,
    CloudSun,
    CloudMoon,
    CloudRain,
    CloudSnow,
    CloudLightning,
    CloudDrizzle,
    Droplets,
    Wind,
    RefreshCw,
} from 'lucide-react'

import weatherApi from '../../../services/api/weatherApi'
import type { WeatherData } from '../../../services/api/weatherApi'

interface WeatherWidgetProps {
    location: string
}

function getWeatherInfo(code: number, isDay: boolean) {
    if (code === 0) {
        return {
            label: isDay ? 'Clear sky' : 'Clear night',
            Icon: isDay ? Sun : Moon,
            animation: isDay ? 'weather-sunny' : '',
        }
    }

    if (code === 1 || code === 2) {
        return {
            label: 'Partly cloudy',
            Icon: isDay ? CloudSun : CloudMoon,
            animation: '',
        }
    }

    if (code === 3 || code === 45 || code === 48) {
        return {
            label: code === 3 ? 'Overcast' : 'Foggy',
            Icon: Cloud,
            animation: 'weather-cloudy',
        }
    }

    if (code >= 51 && code <= 57) {
        return {
            label: 'Drizzle',
            Icon: CloudDrizzle,
            animation: 'weather-rain',
        }
    }

    if (code >= 61 && code <= 67) {
        return {
            label: 'Rain',
            Icon: CloudRain,
            animation: 'weather-rain',
        }
    }

    if (code >= 71 && code <= 77) {
        return {
            label: 'Snow',
            Icon: CloudSnow,
            animation: 'weather-snow',
        }
    }

    if (code >= 80 && code <= 82) {
        return {
            label: 'Rain showers',
            Icon: CloudRain,
            animation: 'weather-rain',
        }
    }

    if (code === 85 || code === 86) {
        return {
            label: 'Snow showers',
            Icon: CloudSnow,
            animation: 'weather-snow',
        }
    }

    if (code >= 95) {
        return {
            label: 'Thunderstorm',
            Icon: CloudLightning,
            animation: 'weather-rain',
        }
    }

    return {
        label: 'Unknown',
        Icon: Cloud,
        animation: '',
    }
}

export default function WeatherWidget({ location }: WeatherWidgetProps) {
    const [weather, setWeather] = useState<WeatherData | null>(null)
    const [isLoading, setIsLoading] = useState(true)
    const [error, setError] = useState(false)

    useEffect(() => {
        let isMounted = true

        const loadWeather = async () => {
            try {
                setError(false)

                if (!weather) {
                    setIsLoading(true)
                }

                const result = await weatherApi.getCurrentWeather(location)

                if (isMounted) {
                    setWeather(result)
                }
            } catch (err) {
                console.error('Weather loading failed:', err)

                if (isMounted) {
                    setError(true)
                }
            } finally {
                if (isMounted) {
                    setIsLoading(false)
                }
            }
        }

        void loadWeather()

        const intervalId = window.setInterval(
            () => void loadWeather(),
            15 * 60 * 1000,
        )

        return () => {
            isMounted = false
            window.clearInterval(intervalId)
        }
    }, [location])

    if (isLoading && !weather) {
        return (
            <div className="flex items-center gap-2 rounded-xl bg-surface px-3 py-2 text-sm text-text-secondary">
                <RefreshCw size={15} className="animate-spin" />
                <span>Loading weather...</span>
            </div>
        )
    }

    if (error && !weather) {
        return (
            <div className="flex items-center gap-2 rounded-xl bg-surface px-3 py-2 text-sm text-text-secondary">
                <Cloud size={18} />
                <span>Weather unavailable</span>
            </div>
        )
    }

    if (!weather) return null

    const info = getWeatherInfo(weather.weatherCode, weather.isDay)
    const WeatherIcon = info.Icon

    return (
        <div
            title={`Feels like ${Math.round(weather.apparentTemperature)}°C`}
            className="flex items-center gap-3 rounded-xl border border-border bg-surface px-3 py-2 shadow-sm"
        >
            <div className={`weather-animation ${info.animation}`}>
                <WeatherIcon size={26} className="text-accent" />
            </div>

            <div className="flex flex-col">
                <span className="text-lg font-bold leading-tight tabular-nums text-text-primary">
                    {Math.round(weather.temperature)}°C
                </span>

                <span className="max-w-28 truncate text-xs text-text-secondary">
                    {info.label} · {location}
                </span>
            </div>

            <div className="h-8 w-px bg-border" />

            <div className="flex flex-col gap-1">
                <span className="flex items-center gap-1 text-xs text-text-secondary">
                    <Droplets size={13} className="text-sky-500" />
                    {weather.humidity}%
                </span>

                <span className="flex items-center gap-1 text-xs text-text-secondary">
                    <Wind size={13} className="text-sky-500" />
                    {Math.round(weather.windSpeed)} km/h
                </span>
            </div>

            {isLoading && (
                <RefreshCw
                    size={13}
                    className="animate-spin text-text-secondary"
                />
            )}
        </div>
    )
}
