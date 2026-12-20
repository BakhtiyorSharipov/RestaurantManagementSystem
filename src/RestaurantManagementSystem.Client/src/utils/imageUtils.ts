export const getImageUrl = (
    imageUrl?: string | null,
): string | null => {
    if (!imageUrl) return null

    try {
        return new URL(imageUrl, window.location.origin).toString()
    } catch {
        return null
    }
}
