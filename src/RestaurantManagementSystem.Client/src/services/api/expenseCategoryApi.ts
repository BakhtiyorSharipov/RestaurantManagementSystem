
import apiClient from './apiClient'

import type {
    ExpenseCategoryDto,
    CreateExpenseCategoryRequest,
    UpdateExpenseCategoryRequest,
    GetExpenseCategoriesParams,
} from '../../features/expenses/types/expense.types'

import type { PaginationResponse } from '../../types/pagination.types'

const expenseCategoryApi = {
    getExpenseCategories: async (
        params: GetExpenseCategoriesParams = {},
    ): Promise<PaginationResponse<ExpenseCategoryDto>> => {
        const response = await apiClient.get('/expense-categories', {
            params: {
                page: 1,
                pageSize: 100,
                ...params,
            },
        })

        return response.data
    },

    getExpenseCategoryById: async (
        id: string,
    ): Promise<ExpenseCategoryDto> => {
        const response = await apiClient.get(`/expense-categories/${id}`)
        return response.data
    },

    createExpenseCategory: async (
        request: CreateExpenseCategoryRequest,
    ): Promise<ExpenseCategoryDto> => {
        const response = await apiClient.post('/expense-categories', request)
        return response.data
    },

    updateExpenseCategory: async (
        id: string,
        request: UpdateExpenseCategoryRequest,
    ): Promise<ExpenseCategoryDto> => {
        const response = await apiClient.put(
            `/expense-categories/${id}`,
            request,
        )
        return response.data
    },

    deactivateExpenseCategory: async (id: string): Promise<void> => {
        await apiClient.put(`/expense-categories/${id}/deactivate`)
    },

    reactivateExpenseCategory: async (id: string): Promise<void> => {
        await apiClient.put(`/expense-categories/${id}/reactivate`)
    },
}

export default expenseCategoryApi
