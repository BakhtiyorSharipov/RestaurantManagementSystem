
export interface WeatherData {
    temperature: number
    apparentTemperature: number
    humidity: number
    windSpeed: number
    weatherCode: number
    isDay: boolean
    time: string
}

interface GeocodingResponse {
    results?: {
        latitude: number
        longitude: number
        name: string
        country: string
    }[]
}

interface ForecastResponse {
    current: {
        temperature_2m: number
        apparent_temperature: number
        relative_humidity_2m: number
        wind_speed_10m: number
        weather_code: number
        is_day: number
        time: string
    }
}

const weatherApi = {
    getCurrentWeather: async (location: string): Promise<WeatherData> => {
        const geocodingUrl = new URL(
            'https://geocoding-api.open-meteo.com/v1/search',
        )

        geocodingUrl.searchParams.set('name', location)
        geocodingUrl.searchParams.set('count', '1')
        geocodingUrl.searchParams.set('language', 'en')
        geocodingUrl.searchParams.set('format', 'json')

        const geocodingResponse = await fetch(geocodingUrl)

        if (!geocodingResponse.ok) {
            throw new Error('Failed to find weather location.')
        }

        const geocodingData: GeocodingResponse =
            await geocodingResponse.json()

        const coordinates = geocodingData.results?.[0]

        if (!coordinates) {
            throw new Error(`Location "${location}" was not found.`)
        }

        const forecastUrl = new URL(
            'https://api.open-meteo.com/v1/forecast',
        )

        forecastUrl.searchParams.set(
            'latitude',
            String(coordinates.latitude),
        )
        forecastUrl.searchParams.set(
            'longitude',
            String(coordinates.longitude),
        )
        forecastUrl.searchParams.set(
            'current',
            [
                'temperature_2m',
                'apparent_temperature',
                'relative_humidity_2m',
                'wind_speed_10m',
                'weather_code',
                'is_day',
            ].join(','),
        )
        forecastUrl.searchParams.set('timezone', 'auto')

        const forecastResponse = await fetch(forecastUrl)

        if (!forecastResponse.ok) {
            throw new Error('Failed to retrieve current weather.')
        }

        const forecastData: ForecastResponse =
            await forecastResponse.json()

        const current = forecastData.current

        return {
            temperature: current.temperature_2m,
            apparentTemperature: current.apparent_temperature,
            humidity: current.relative_humidity_2m,
            windSpeed: current.wind_speed_10m,
            weatherCode: current.weather_code,
            isDay: current.is_day === 1,
            time: current.time,
        }
    },
}

export default weatherApi
