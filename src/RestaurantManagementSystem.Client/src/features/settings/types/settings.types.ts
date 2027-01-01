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
    /** Non-cash payment providers offered at the till, e.g. ["Alif", "DC"]. */
    nonCashProviders: string[] | null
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
    /** Comma-separated provider names. */
    nonCashProviders: string
}