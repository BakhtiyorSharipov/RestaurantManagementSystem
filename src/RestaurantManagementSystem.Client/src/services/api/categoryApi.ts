
import apiClient from './apiClient'

import type {
    CategoryDto,
    CreateCategoryRequest,
    GetCategoriesParams,
    UpdateCategoryRequest,
} from '../../features/categories/types/category.types'

import type { PaginationResponse } from '../../types/pagination.types'

const categoryApi = {
    getCategories: async (
        params: GetCategoriesParams = {},
    ): Promise<PaginationResponse<CategoryDto>> => {
        const response = await apiClient.get<PaginationResponse<CategoryDto>>(
            '/categories',
            {
                params: {
                    page: 1,
                    pageSize: 100,
                    isActive: true,
                    ...params,
                },
            },
        )

        return response.data
    },

    getCategoryById: async (id: string): Promise<CategoryDto> => {
        const response = await apiClient.get<CategoryDto>(
            `/categories/${id}`,
        )

        return response.data
    },

    createCategory: async (
        request: CreateCategoryRequest,
    ): Promise<CategoryDto> => {
        const response = await apiClient.post<CategoryDto>(
            '/categories',
            request,
        )

        return response.data
    },

    updateCategory: async (
        id: string,
        request: UpdateCategoryRequest,
    ): Promise<CategoryDto> => {
        const response = await apiClient.put<CategoryDto>(
            `/categories/${id}`,
            request,
        )

        return response.data
    },

    deactivateCategory: async (id: string): Promise<void> => {
        await apiClient.put(`/categories/${id}/deactivate`)
    },

    reactivateCategory: async (id: string): Promise<void> => {
        await apiClient.put(`/categories/${id}/reactivate`)
    },
}

export default categoryApi
