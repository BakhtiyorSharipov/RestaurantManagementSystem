import apiClient from './apiClient'

import type {
    RestaurantSettingsDto,
    UpdateRestaurantSettingsRequest,
} from '../../features/settings/types/settings.types'

const settingsApi = {
    get: async (): Promise<RestaurantSettingsDto> => {
        const response = await apiClient.get<RestaurantSettingsDto>(
            '/settings',
        )

        return response.data
    },

    update: async (
        request: UpdateRestaurantSettingsRequest,
    ): Promise<RestaurantSettingsDto> => {
        const formData = new FormData()

        formData.append('RestaurantName', request.restaurantName)
        formData.append('PhoneNumber', request.phoneNumber)
        formData.append('Address', request.address)

        formData.append('PrimaryColor', request.primaryColor)
        formData.append('AccentColor', request.accentColor)

        formData.append(
            'IsClockEnabled',
            String(request.isClockEnabled),
        )

        formData.append(
            'IsWeatherEnabled',
            String(request.isWeatherEnabled),
        )

        formData.append('WeatherLocation', request.weatherLocation)

        if (request.image) {
            formData.append('Image', request.image)
        }

        const response = await apiClient.put<RestaurantSettingsDto>(
            '/settings',
            formData,
        )

        return response.data
    },
}

export default settingsApi