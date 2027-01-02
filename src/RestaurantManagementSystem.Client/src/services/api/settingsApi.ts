import apiClient, { UPLOAD_TIMEOUT_MS } from './apiClient'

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
        formData.append('NonCashProviders', request.nonCashProviders)
        formData.append('PayLaterEnabled', String(request.payLaterEnabled))
        formData.append('SeparateCustomerSales', String(request.separateCustomerSales))

        if (request.image) {
            formData.append('Image', request.image)
        }

        const response = await apiClient.put<RestaurantSettingsDto>(
            '/settings',
            formData,
            // The logo upload can take longer than the default 15 s over Wi-Fi.
            { timeout: UPLOAD_TIMEOUT_MS },
        )

        return response.data
    },
}

export default settingsApi