
export interface CategoryDto {
    id: string
    name: string
    isActive: boolean
    createdAtUtc: string
}

export interface CreateCategoryRequest {
    name: string
}

export type UpdateCategoryRequest = CreateCategoryRequest

export interface GetCategoriesParams {
    page?: number
    pageSize?: number
    search?: string
    isActive?: boolean
}
