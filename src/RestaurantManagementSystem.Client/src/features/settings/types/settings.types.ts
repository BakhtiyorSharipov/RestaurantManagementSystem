export interface RestaurantSettingsDto {
    id: string
    restaurantName: string
    logoUrl: string | null
    phoneNumber: string | null
    address: string | null
    primaryColor: string
    accentColor: string
    isClockEnabled: boolean
    isWeatherEnabled: boolean
    weatherLocation: string | null
    createdAtUtc: string
    updatedAtUtc: string | null
}

export interface UpdateRestaurantSettingsRequest {
    restaurantName: string
    phoneNumber: string
    address: string
    primaryColor: string
    accentColor: string
    isClockEnabled: boolean
    isWeatherEnabled: boolean
    weatherLocation: string
    image: File | null
}