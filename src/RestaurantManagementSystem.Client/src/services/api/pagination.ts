import type { PaginationResponse } from '../../types/pagination.types'

/**
 * Reads every page of a list. The API returns at most 100 items per page, and the till must
 * show the whole menu, however large.
 */
export async function fetchAllPages<T>(
    fetchPage: (page: number) => Promise<PaginationResponse<T>>,
): Promise<T[]> {
    const items: T[] = []

    for (let page = 1; ; page++) {
        const response = await fetchPage(page)
        items.push(...response.items)

        if (!response.hasNextPage || response.items.length === 0) {
            return items
        }
    }
}
