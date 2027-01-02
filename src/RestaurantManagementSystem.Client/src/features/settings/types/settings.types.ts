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
    /** Regular customers may take orders now and pay later (each customer must allow it too). */
    payLaterEnabled: boolean
    /** Reports show sales to regular customers apart from walk-in sales. */
    separateCustomerSales: boolean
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
    payLaterEnabled: boolean
    separateCustomerSales: boolean
}