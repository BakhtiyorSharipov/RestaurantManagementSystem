import apiClient from '../services/api/apiClient'

export const getImageUrl = (
    imageUrl?: string | null,
): string | null => {
    if (!imageUrl) return null

    return new URL(
        imageUrl,
        apiClient.defaults.baseURL,
    ).toString()
}